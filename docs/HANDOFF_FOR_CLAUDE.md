# Umbra Reach — Handoff Note for Claude

**Date:** 2026-12-20  
**Project:** `/home/saint/projeler/control protocol` (Unity `6000.7.0f1`, URP `17.7.0`, Input System `6.7.0`, `activeInputHandler = 1`, `com.unity.cloud.gltfast@6.22.0`, UI Toolkit + TMP SDF)  
**Updated by:** Antigravity

---

## High-Level Shift (Important!)
The earlier 6-sector rectangular shuttle-piloting prototype (`Assets/Scripts/`, `Assets/Editor/UmbraReach/UmbraReachSceneBuilder.cs`) was **retired/disconnected**. The shipped game is now a full **3D 7-Hexagon Plague Inc.-style Macro-Strategy & Text-Based Infection RPG** living in `Assets/_Project/` (namespace `UmbraReach.Plague`), built over the finalized **7-hex honeycomb Blender diorama** (`ArtSource/scene1.blend` → `Assets/Models/UmbraReach/scene1.glb`, `scene1_eclipse.glb`, `hex_layout.json`).

---

## Everything Built & Verified (0 Compile Errors, Win64 `.exe` Shipped)

### 1. Finalized 7-Hex Blender Diorama & `hex_layout.json`
- Original rectangular scene backed up to `ArtSource/scene1_rect_backup.blend`.
- Rebuilt `ArtSource/scene1.blend` into 7 pointy-top regular hexagons (`R = 60m`, `flat_to_flat = 103.923m`, `center_to_center = 106m`, `seam = 2.077m`, `43,244` exported tris, `0` submerged crystals/blooms, old clouds & solid yellow vent cones deleted, river Z-fighting fixed).
- Exported `scene1.glb` (Day), `scene1_eclipse.glb` (Eclipse), `hex_layout.json` (copied into `Assets/Models/UmbraReach/`), and top-down renders `ArtSource/renders/hex_day.png` & `hex_eclipse.png`.
- All 8 GLB root nodes verified in Unity (`Hex_0_Center`..`Hex_6_SE` + `Hex_Connectors`); `StrategicCameraController` uses wide 60° ortho framing (`baseYaw = 180`, `defaultSize = 152`, `farClipPlane = 1200`) with zoom, right-drag pan, `Q`/hold-`E` orbit, and micro camera shake.

### 2. 7 Hex Biome Conditions & Strategic Friction
Implemented in `Assets/_Project/Scripts/Board/SectorNode.cs` & `OutbreakManager.cs` (shown on hex pills & Selected Hex Card with amber warnings + 1-click **`VIEW IN TREE`** button):
- **H0 Core Citadel (`ARMORED`)**: Sealed until Stage 2; `-50%` hull resistance after breach (counter: `Total Convergence` / `Apex Bio-Film`).
- **H1 East Landing Pads (`AIR HUB`)**: Purge Shuttle launch hub (`Hex1_LandingPad_Main`); `-40%` ground spread (counter: `Air Vectors`, +4% shuttle piggyback).
- **H2 Relay Ridge (`SIGNAL`)**: Stage 2 `Prop_RelayConsole`; `+18%` global Purge speed while uninfected (counter: `Signal Ghost`).
- **H3 Garden Terraces (`BIO-FLORA`)**: `+35%` natural Bloom speed (ideal Patient Zero).
- **H4 West River Basin (`AQUATIC`)**: `-35%` spread & slower river crossings (counter: `Tidal Currents`, +25% & 2× river seeding).
- **H5 Hydro Docks (`COLD/WET`)**: `-45%` spread, spawns richer `+1 BP` bubbles; `Prop_BarrierGate.01` drops in sync with H0 (counter: `Cryo-Membrane`).
- **H6 Canyon Vent Floor (`THERMAL`)**: `-60%` suppression + 7 erupting steam vents `Hex6_HazardVent_00..06` (counter: `Sulfur Shell`).

### 3. 14-Node Branching Evolution Matrix (`[Tab]` Auto-Pauses)
- `EvolutionTreeManager.cs` & `EvolutionTreeUI.cs`: Replaced the old 3-column list with a connected `Painter2D` vector node graph over a faint tactical grid.
- Auto-pauses simulation via `OutbreakManager.SetPause("evolution", open)` and restores prior `1x`/`2x`/`3x` speed on close.
- Genuine forks & reconvergences across **Transmission** (`Spore Drift` → `Tidal Currents` / `Air Vectors` → `Canyon Leap`), **Adaptation** (`Photophobia` → `Cryo-Membrane` / `Sulfur Shell` → `Apex Bio-Film`), **Disruption** (`Data Rot` → `Signal Ghost` / `Shuttle Hijack` → `Lock Spike`), merging via cross-branch prerequisites into **2 Dominion Apexes** (`Total Convergence`, `Neural Override` with 72m bubble chain-pop).
- Includes **Devolve (`+65% BP` refund)** for non-prerequisite nodes, top strip mini-meters (**Infectivity**, **Alert**, **Cure Defense**), **7 hex adaptation chips (`H0`–`H6`)**, and right-hand Inspector Drawer.

### 4. Text-Based Infection RPG System (`[L] LOG`) & Ending Archetypes
- `InfectionRPGManager.cs` & `RPGDialogueUI.cs`: 12 concise TRAPPIST-1e encounters (Patient Zero Awakening, H1–H6 first infections, First Eclipse, Purge 50%, flagship 3-way **Stage 2 Relay Console Breach**, Stage 3 Core Entry, Evacuation Council) with **8 trait-gated Evolution choices** (glowing gold/violet when owned, clearly locked with required trait name when unowned).
- Auto-pausing terminal modal with animated typewriter reveal (`Space`/click skips instantly), soft muted `PlayTypeTick()` SFX, consequence pills & outcome readout, `>= 20s` non-milestone breathing room, scrollable **`[L] LOG`** Chronicle Drawer, `Stealth`/`Swarm`/`Dominion` alignment tracking, and dynamic EndScreen Narrative Archetypes (`SILENT SOVEREIGN`, `THERMAL LEVIATHAN`, `APEX CONVERGENCE`, `IRON OVERLORD`, `SWARM ASCENDANT`, or defeat archetypes).

### 5. Dynamic Gameplay, Juice & Audio Overhaul
- **Alert (`0–100%`)** risk-reward loop (high Alert grants bonus BP but wakes Purge earlier & speeds cure research) + **`[R] SPORE SURGE`** active ability (20s cooldown / 14s with Apex Bio-Film) with violet shockwave burst.
- **ColonyEventManager.cs**: 4 timed 15s left-side risk/reward Colony Events (*Solar Flare*, *Data Leak*, *Eclipse Spore Bloom*, *Purge Convoy Dispatch* launching golden Armored Convoys).
- **PlagueFeedbackFX.cs**: Bubble pop combos (`x1 → x2 → x3`, 2.5s window, bonus BP + rising harmonic chime), volatile double-value Eclipse bubbles, projected floating world-space text, and expanding hexagonal shockwave rings.
- **WASD Command Reticle + Physics**: `CommandReticleController.cs` (`Rigidbody` + `Collider` + clamped hex bounds) + 7 bouncing `PhysicalSupplyPod`s (`OnCollisionEnter`) + 5 if/else `HunterDroneAI`s + `PurgeFleetLauncher`/`PurgePlaneController`.
- **ProceduralAudioManager.cs**: Rebuilt with 3 mathematically quantized click-free adaptive music layers (Base Bed, Eclipse Sub+Shimmer, Purge Tension Pulse past 35%/70%) + 6-voice pooled ADSR/low-pass multi-variation SFX + Top Bar `VOL`/`MUTE` & Pause/Menu Master Volume slider (0 external audio files).

### 6. Visual Polish, Custom Fonts & Cohesive Sci-Fi UI Theme
- **URP Post-Processing Fixed**: Repaired null component slots in `VolumeProfile_Day.asset` and `VolumeProfile_Eclipse.asset` (ACES Tonemapping, thresholded Bloom `1.05–1.12`, Vignette, Day/Eclipse ColorAdjustments) + legible slate-navy Eclipse shadows.
- **Environment Polish**: Dual-layer counter-drifting 2.8 km turquoise ocean (`OceanScroller.cs`), 18 distant basalt sea stacks, river mist ribbons, ambient spore motes, translucent scrolling-scanline hexagonal Quarantine Force-Field (`Mesh_HexBarrierWall.asset`), Stage 2 directional cue arc, and animated traveling pulse orbs on all 12 Bezier `TransmissionLine`s.
- **UmbraUITheme.cs + Custom Fonts**: Procedural 9-sliced chamfered slate-navy glass panels (`#07131CE8`), corner brackets, glossy leading-edge progress bars, Sun/Eclipse & diamond icons, 7 bottom-bar hex pips, and **Kenney UI Pack (CC0)** (`Kenney Future.ttf` Display, `Kenney Future Narrow.ttf` Numeric) + `Noto Sans` Body with SDF fallback chains (zero tofu boxes, `letterSpacing = 0`, `InvariantCulture` everywhere).
- **Startup Flow**: `UmbraReachPlayModeStartup.cs` (`Umbra Reach > Always Play From MainMenu`, ON by default), `PlagueSceneFlow.Load(...)` resetting `Time.timeScale`, `AudioListener.pause`, and audio tension cleanly, `PanelSettings` `ScaleWithScreenSize` (`1920x1080`, `match = 0.5`), and `EditorBuildSettings` `[0] MainMenu`, `[1] ColonyOutpost_Level1`, `[2] EndScreen`.

### 7. Standalone Build & Release Deliverables (All Verified in `Releases/`)
- Added `Assets/_Project/Editor/UmbraReachBuildScript.cs` (`Umbra Reach > Build Windows x64 (.exe)` + CLI `-executeMethod UmbraReachBuildScript.PerformWindowsBuild`, `Mono2x`, `x86_64`, `BuildOptions.None`).
- Ran full headless Windows x64 release build in Unity `6000.7.0f1`: **Succeeded (`0` errors, `135.2 MB` uncompressed, `0` missing/shader/font warnings)** — log at `Builds/build_win64.log`.
- Packaged & CRC-verified all 4 deliverables in `Releases/`:
  - `Releases/UmbraReach_Win64.zip` (`52.84 MB`) — playable Windows x64 `.exe` + `_Data` + DLLs (DoNotShip/BackUp excluded)
  - `Releases/UmbraReach_UnityProject.zip` (`3.16 MB`) — clean Unity project source for course submission
  - `Releases/UmbraReach_GitHub.zip` (`39.37 MB`) — full GitHub repo with `Assets/`, `ArtSource/`, `docs/UmbraReach_Presentation.pdf`, `README.md`, `.gitignore` (max single file `4.32 MB`)
  - `Releases/UmbraReach_Presentation.pdf` (`2.23 MB`) — visually QA-checked 10-slide 16:9 presentation deck
