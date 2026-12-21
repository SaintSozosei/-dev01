# Umbra Reach

A 3D Plague Inc.-style macro-strategy & text-based infection RPG set on a 7-hexagon TRAPPIST-1e space colony diorama, built in **Unity 6 (6000.7.0f1, URP)**.

![Day Overview](ArtSource/renders/hex_day.png)

## Quick Links
- **Presentation Deck (PDF)**: [docs/UmbraReach_Presentation.pdf](docs/UmbraReach_Presentation.pdf)
- **Game Design Document**: [docs/GDD.md](docs/GDD.md)
- **Playable Windows x64 Build**: Download `UmbraReach_Win64.zip` from **GitHub Releases**, extract all files, and launch `UmbraReach.exe`.

## Core Features
- **7-Hex Strategic Board (`hex_layout.json`)**: Distinct hex biome conditions (`ARMORED`, `AIR HUB`, `SIGNAL`, `BIO-FLORA`, `AQUATIC`, `COLD/WET`, `THERMAL`) with live resistance warnings and 1-click Evolution deep-links.
- **14-Node Branching Evolution Matrix (`[Tab]`)**: Genuine forks, cross-branch Dominion apexes (`Total Convergence`, `Neural Override`), auto-pause on open, and Devolve (+65% BP refund).
- **Text-Based Infection RPG (`[L] LOG`)**: 12 TRAPPIST-1e transmissions with typewriter reveal, 8 trait-gated choices, Stage 2 multi-choice Relay Breach, alignment tracking (`Stealth`/`Swarm`/`Dominion`), and Narrative Ending Archetypes.
- **Dynamic Simulation**: Dual Bloom vs. Colony Purge race, Stealth vs. Alert risk-reward, `[R] Spore Surge` ability, timed Colony Events, volatile Eclipse bubbles + pop combos, Purge Shuttles & Armored Convoys, Hunter Drones, Hazard Vents, WASD Command Reticle, and physics Supply Pods.
- **Adaptive Procedural Audio & Sci-Fi UI**: 3 crossfading synthesized music layers + pooled multi-variation ADSR SFX (zero external audio files), procedural 9-sliced `UmbraUITheme`, and Kenney UI Pack (CC0) + Noto Sans SDF typography.

## Opening & Building in Unity
1. Install **Unity 6000.7.0f1** with **Windows Build Support (Mono)**.
2. Open this repository folder in Unity Hub (`MainMenu.unity` is configured as the startup scene).
3. Menu shortcuts:
   - `Umbra Reach > Build All Scenes` — rebuilds `MainMenu`, `ColonyOutpost_Level1`, and `EndScreen`.
   - `Umbra Reach > Build Windows x64 (.exe)` — exports release build to `Builds/Win64/UmbraReach.exe` (`Mono2x`, `x86_64`, `1920x1080 FullScreenWindow`).
   - `Umbra Reach > Always Play From MainMenu` — ensures Play Mode starts at `MainMenu.unity`.

## Repository Layout
- `Assets/` — C# gameplay/UI/Editor scripts (`UmbraReachBuildScript.cs`, `UmbraReachPlagueBuilder.cs`), scenes, imported GLBs, URP Volume profiles, procedural UI theme, and fonts.
- `ArtSource/` — Original Blender `.blend` scene, Day/Eclipse `.glb` exports, `hex_layout.json`, modular props, and renders.
- `docs/` — Presentation PDF (`UmbraReach_Presentation.pdf`), `GDD.md`, and setup notes.
- `refs/` — Look-dev reference renders.
