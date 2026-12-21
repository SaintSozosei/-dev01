# Scene 1: ColonyOutpost_Level1 (build report)

> Source folder for art: Unity imports the GLBs from `Assets/Models/UmbraReach/`. This folder keeps the `.blend`, renders and spare GLB copies outside Unity's import.

Built from scratch in Blender 5.3 against `refs/ref_day.webp` and `refs/ref_eclipse.webp`, with layout and colours taken from `docs/GDD.md`. No AI-generated source meshes were used.

## Files

| File | What it is |
| --- | --- |
| `scene1.glb` | Whole level, **day** material state (Y-up, 1 unit = 1 m, no lights or cameras) |
| `scene1_eclipse.glb` | Same geometry, **eclipse** material state (warm windows, amber thrusters, stronger violet Bloom) |
| `scene1.blend` | Source file. The scene property **`eclipse`** (0–1) drives the sun, sky, water and every emissive material at once, mirroring the GDD's `EclipseWeight`. A second scene, `PropSheet`, is only for the prop render. |
| `props/*.glb` (also in `Assets/Models/UmbraReach/props/`) | Each modular prop exported alone, at the origin |
| `ArtSource/renders/` | Key art, GDD gameplay camera and overview, each in day and eclipse; `props_sheet.png`; `compare.png` (references next to results) |

## Contents

| Group | Objects | Triangles |
| --- | --- | --- |
| Terrain | Stepped west terraces, east plateau, beach, rock flats, ~340 basalt columns, river (3 water layers) | ~6.6k |
| Colony | Spire Core (winged deck bridging the canyon, lobed tower with glass ribbons, 4 fins, arched legs, glass lift shaft, mast), Hangar Ring, 5 pavilions and 3 domes | ~5.8k |
| Foliage | Tree, bush, alien-frond and boulder clusters, one object per GDD sector, plus 9 palms | ~21k |
| Props (unique mesh) | Energy crystal 110, relay console 272, barrier gate 188 (+field), hazard vent 200 (+plume 20), Warden drone 140, Bloom large 344 / small 184, landing pad 476 | — |
| Shuttle | `Shuttle_Kestrel` with ring nacelles, 2.4 × 2.2 m (GDD size) | 406 |
| **Total drawn** | 77 nodes, 27 unique meshes (copies share one mesh) | **~42k** (35.7k unique) |

Placed instances: 16 crystals, 2 gates (Stabilization Gate on the spire deck, Dock Gate on the beach), 7 vents in a ring on the Canyon Floor (3 with plumes), 4 drones, 13 Bloom clusters (dense in the Hydro Docks, the GDD's outbreak origin), 1 landing pad, 1 relay console.

Markers (empties): `PlayerSpawn_HangarRing`, `FlightPlane`, `Sector_SpireCore`.

## Decisions

- **Flat colour materials, no textures or UVs.** 33 PBR materials named by role (`M_HullWhite`, `M_Crystal`, `M_DroneRed`…), following the GDD colour rules: red for drones, yellow for fixed hazards, violet for the Bloom, cyan for collectibles. Emission above 1 uses `KHR_materials_emissive_strength`.
- **Front faces −Y in Blender**, so props and the shuttle face +Z after glTF import.
- **Map area matches the GDD** (120 × 160 m). The plateau tops are at 12 m, so the shuttle and drones fly at **16 m**. The GDD says the flight plane is at Y = 6; that needs updating to 16, or the level should be lowered 10 m in Unity.
- Single-face geometry (pad markings, moss patches, leaves, Bloom veins, screens, barrier field) is double-sided or flipped to face up. Everything else culls back faces.

## Known limits

- The style is stylized low-poly. It matches the references' layout, palette and two lighting moods, not their painted detail.
- The clouds, sun, window lights and shuttle spotlight are in the `RenderOnly` collection and are **not** in the GLBs. In Unity they should come from the CycleManager lights and post-processing (GDD §2.4).
- A world-volume haze rendered black in EEVEE with the orthographic camera, so the renders have no haze.
- There are no UVs. Enable lightmap UV generation on import if you bake lighting (glTFast doesn't generate them; Unity's FBX path does).
- The terrain is extruded prisms with vertical cliffs, not a heightmap Terrain.
