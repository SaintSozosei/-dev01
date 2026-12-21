# Umbra Reach — Unity 6.7 (URP) Setup & Wiring Guide

All assets from Claude's workspace (`docs/GDD.md`, `scene1.glb`, `scene1_eclipse.glb`, and `props/*.glb`) have been copied into this Unity project, and all modular C# gameplay, UI Toolkit, procedural audio, and Editor automation scripts have been generated.

## Step-by-Step Unity Editor Setup (2 Clicks)

1. **Open the Project in Unity `6000.7.0f1`**
   - Open `/home/saint/projeler/control protocol` in Unity Hub.
   - Wait for initial C# compilation to finish (verify 0 errors in Console).

2. **Install glTFast (`com.unity.cloud.gltfast`)**
   - In the top menu bar, click **`Tools > Umbra Reach > 1. Install glTFast Package`**.
   - Wait until the Console prints `[UmbraReach] GLB assets reimported!`.
   - Confirm in the Project window that `Assets/Models/UmbraReach/scene1.glb` and `props/*.glb` now show 3D Prefab icons (no longer raw files).

3. **Auto-Build All 3 Scenes, Data Assets, Tags, Layers & URP Volumes**
   - Click **`Tools > Umbra Reach > 2. Build All Scenes (MainMenu, Level1, EndScreen)`**.
   - This automatically creates and wires:
     - **Tags & Layers + Collision Matrix** (GDD §3.2): `Shuttle`, `Enemy`, `Prop`, `Boundary`, `Environment`, `Trigger`, `EnemyBlocker`, `EnemySense`.
     - **ScriptableObject Assets** in `Assets/_Project/Data/`: `ShuttleStats.asset`, `Difficulty_Cadet/Colonist/Commander.asset`, all 6 `UpgradeData` assets, `LightingPreset_Day/Eclipse.asset`, and URP `VolumeProfile_Day/Eclipse.asset` (ACES Tonemapping, HDR Bloom, Vignette, ColorAdjustments, WhiteBalance).
     - **UI Toolkit Assets** in `Assets/UI/`: `UmbraReach.uss`, `UmbraReachTheme.tss`, and `PanelSettings.asset`.
     - **3 Scenes in Build Settings**:
       - `0`: `Assets/_Project/Scenes/MainMenu.unity` (Splash -> Main Menu -> Difficulty -> Options -> How to Play -> Credits over live 4x Day/Eclipse spire backdrop)
       - `1`: `Assets/_Project/Scenes/ColonyOutpost_Level1.unity` (Full playable Level 1 bound directly to `scene1.glb` node coordinates at `Y = 16m`)
       - `2`: `Assets/_Project/Scenes/EndScreen.unity` (Win 1-3 Stars Day backdrop / Lose Reason Eclipse backdrop + stats)

4. **Press Play & Verify**
   - Open `Assets/_Project/Scenes/MainMenu.unity` (or stay in `ColonyOutpost_Level1.unity`) and click **Play**.
   - **Controls**: `WASD` / Arrows fly KESTREL at 16m, `Left Shift` boosts, `E` (press/hold) interacts with Pylons / Scrubbers / Relay Console / Array Switches / Stabilization Gate / Docking Pad Shop, `Tab` toggles the live 6-Sector Colony Map, `Esc`/`P` pauses.
   - **Dev Debug Hotkeys** (Editor / Development builds, GDD §6.2):
     - `F1`: +10 Crystal Shards
     - `F2`: Fill O2 & Energy to 100%
     - `F3`: Advance to next Quest Stage
     - `F4`: Force Total Eclipse immediately
     - `F5`: Set O2 to 0 (test Loss flow -> EndScreen)

## Manual Tuning & Inspection Points

- **Shuttle speed & map bounds**: `Assets/_Project/Data/ShuttleStats.asset` (`flightHeight = 16`, `baseSpeed = 8`, `boostMultiplier = 1.6`, `minBounds/maxBounds = [-60,60] x [-80,80]`).
- **Difficulty balance**: `Assets/_Project/Data/Difficulty_Cadet.asset`, `Difficulty_Colonist.asset`, `Difficulty_Commander.asset`.
- **Day / Eclipse lighting**: `CycleManager` on `--- SYSTEMS ---/CycleManager` interpolates `LightingPreset_Day`/`Eclipse`, dual Global Volume weights (`PostProcess_Day`/`PostProcess_Eclipse`), and `scene1.glb` material emissions (`M_Glass`, `M_Canopy`, `M_Thruster`, `M_PadLight`, `M_Water`, `M_Bloom`) to match `scene1_eclipse.glb`.
- **Adding Static Cliff Colliders (optional)**: If you want physical wall collisions on specific cliff or spire meshes inside `Scene1_GLB`, select `Terrain_*` or `Colony_SpireCore` children under `--- ENVIRONMENT ---/Scene1_GLB`, set Layer to `Environment`, and add a `BoxCollider` or `MeshCollider` extending through `Y = 16`.
