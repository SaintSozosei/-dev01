using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UIElements;
using TMPro;
using UmbraReach.Audio;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Plague;

namespace UmbraReach.PlagueEditor
{
    /// <summary>
    /// One-click rebuild of the 7-hex Plague Inc. edition of Umbra Reach:
    /// Umbra Reach ▸ Build All Scenes.
    /// Parses Assets/Models/UmbraReach/hex_layout.json, binds all 8 GLB root nodes (Hex_0_Center..Hex_6_SE + Hex_Connectors),
    /// wires the 7 hex sectors, 12 transmission arcs, Relay Console (Hex_2_NE), Quarantine Barrier (Hex_0_Center + Hex_5_SW gate),
    /// Purge Shuttle Launch Hub (Hex_1_East), 7 timed steam Purge Vents (Hex_6_SE), Hunter Drones, Supply Pods,
    /// wide animated turquoise ocean + distant basalt sea stacks + river mist, and all 16:9 UI Toolkit screens.
    /// </summary>
    public static class UmbraReachPlagueBuilder
    {
        private const string ScenesRoot = "Assets/_Project/Scenes";
        private const string DataRoot = "Assets/_Project/Data";
        private const string PlagueData = "Assets/_Project/Data/Plague";
        private const string ModelsRoot = "Assets/Models/UmbraReach";
        private const string HexLayoutPath = "Assets/Models/UmbraReach/hex_layout.json";
        private const string UiRoot = "Assets/UI";

        private const float PlaneY = 18f;      // command plane (reticle, drones, pods)
        private const float ShuttleY = 22f;    // Purge Shuttle cruise plane
        private static readonly Vector2 BoundsMin = new Vector2(-156f, -148f);
        private static readonly Vector2 BoundsMax = new Vector2(156f, 148f);

        private static readonly string[] ExpectedGlbRoots =
        {
            "Hex_0_Center", "Hex_1_East", "Hex_2_NE", "Hex_3_NW",
            "Hex_4_West", "Hex_5_SW", "Hex_6_SE", "Hex_Connectors"
        };

        // ---- JSON schema for Assets/Models/UmbraReach/hex_layout.json ------------------------------

        [Serializable]
        private class HexLayoutFile
        {
            public string orientation;
            public float circumradius_m = 60f;
            public float flat_to_flat_m = 103.923f;
            public float vertex_to_vertex_m = 120f;
            public float center_to_center_m = 106f;
            public HexLayoutEntry[] hexes;
        }

        [Serializable]
        private class HexLayoutEntry
        {
            public int index;
            public string node_name;
            public string sector_label;
            public float[] unity_gltfast_xyz;
            public int[] neighbor_indices;
        }

        private class Assets
        {
            public PanelSettings Panel;
            public StyleSheet Theme;
            public LightingPreset DayLighting, EclipseLighting;
            public VolumeProfile DayVolume, EclipseVolume;
            public GameObject SceneGlb, ShuttleGlb;
            public Mesh HexAuraMesh, HexBarrierMesh;
            public Material Aura, Line, Plain, Plume, SteamParticle, MistParticle, BarrierField, OceanShimmer;
            public Material BubbleBio, BubbleSpread, BubbleDisrupt, PurgeHull, PodHull, PodBand, Ocean, SeaStack;
            public PhysicsMaterial Bouncy;
        }

        [MenuItem("Umbra Reach/Build All Scenes", false, 0)]
        public static void RebuildAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            try
            {
                BuildAllInternal(showProgress: true);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        /// <summary>Batch-mode entrypoint for automated CLI verification (exits 0 on success, 1 on failure).</summary>
        public static void RebuildAllHeadless()
        {
            try
            {
                BuildAllInternal(showProgress: false);
                Debug.Log("[UmbraReach] Headless 7-hex build SUCCEEDED.");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UmbraReach] Headless 7-hex build FAILED: {ex}");
                EditorApplication.Exit(1);
            }
        }

        private static void BuildAllInternal(bool showProgress)
        {
            if (showProgress) EditorUtility.DisplayProgressBar("Umbra Reach", "Preparing 7-hex assets…", 0.1f);
            EnsureFolder(ScenesRoot);
            EnsureFolder(PlagueData);
            PlayerSettings.productName = "Umbra Reach";
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.runInBackground = true;
            EnsureLayerCollisions();
            PrepareSharedAssets();

            HexLayoutFile layout = LoadHexLayout();

            string menu = $"{ScenesRoot}/MainMenu.unity";
            string level = $"{ScenesRoot}/ColonyOutpost_Level1.unity";
            string end = $"{ScenesRoot}/EndScreen.unity";

            if (showProgress) EditorUtility.DisplayProgressBar("Umbra Reach", "Building MainMenu…", 0.3f);
            BuildMainMenu(menu);

            if (showProgress) EditorUtility.DisplayProgressBar("Umbra Reach", "Building ColonyOutpost_Level1 (7-Hex)…", 0.6f);
            BuildLevel(level, layout);

            if (showProgress) EditorUtility.DisplayProgressBar("Umbra Reach", "Building EndScreen…", 0.85f);
            BuildEndScreen(end);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(menu, true),
                new EditorBuildSettingsScene(level, true),
                new EditorBuildSettingsScene(end, true),
            };
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(menu, OpenSceneMode.Single);
            UmbraReachPlayModeStartup.Enabled = true;
            UmbraReachPlayModeStartup.ApplyStartScene();
            Debug.Log("[UmbraReach] 7-Hex Plague Inc. scenes built: MainMenu (active), ColonyOutpost_Level1, EndScreen. Standalone 1920x1080 FullScreenWindow configured.");
        }

        // ============================================================================================
        // Hex Layout JSON
        // ============================================================================================

        private static HexLayoutFile LoadHexLayout()
        {
            if (File.Exists(HexLayoutPath))
            {
                string json = File.ReadAllText(HexLayoutPath);
                HexLayoutFile parsed = JsonUtility.FromJson<HexLayoutFile>(json);
                if (parsed != null && parsed.hexes != null && parsed.hexes.Length == 7)
                {
                    Debug.Log($"[UmbraReach] Loaded 7-hex layout from {HexLayoutPath} (R={parsed.circumradius_m}m, d={parsed.center_to_center_m}m).");
                    return parsed;
                }
            }

            Debug.LogWarning($"[UmbraReach] {HexLayoutPath} missing or invalid — using built-in 7-hex coordinates.");
            return new HexLayoutFile
            {
                orientation = "pointy-top",
                circumradius_m = 60f,
                flat_to_flat_m = 103.923f,
                vertex_to_vertex_m = 120f,
                center_to_center_m = 106f,
                hexes = new[]
                {
                    new HexLayoutEntry { index = 0, node_name = "Hex_0_Center", sector_label = "Core Citadel",      unity_gltfast_xyz = new[] {    0f, 0f,     0f }, neighbor_indices = new[] { 1, 2, 3, 4, 5, 6 } },
                    new HexLayoutEntry { index = 1, node_name = "Hex_1_East",   sector_label = "East Landing Pads", unity_gltfast_xyz = new[] { -106f, 0f,     0f }, neighbor_indices = new[] { 0, 2, 6 } },
                    new HexLayoutEntry { index = 2, node_name = "Hex_2_NE",     sector_label = "Relay Ridge",       unity_gltfast_xyz = new[] {  -53f, 0f, -91.8f }, neighbor_indices = new[] { 0, 1, 3 } },
                    new HexLayoutEntry { index = 3, node_name = "Hex_3_NW",     sector_label = "Garden Terraces",   unity_gltfast_xyz = new[] {   53f, 0f, -91.8f }, neighbor_indices = new[] { 0, 2, 4 } },
                    new HexLayoutEntry { index = 4, node_name = "Hex_4_West",   sector_label = "West River Basin",  unity_gltfast_xyz = new[] {  106f, 0f,     0f }, neighbor_indices = new[] { 0, 3, 5 } },
                    new HexLayoutEntry { index = 5, node_name = "Hex_5_SW",     sector_label = "Hydro Docks",       unity_gltfast_xyz = new[] {   53f, 0f,  91.8f }, neighbor_indices = new[] { 0, 4, 6 } },
                    new HexLayoutEntry { index = 6, node_name = "Hex_6_SE",     sector_label = "Canyon Vent Floor", unity_gltfast_xyz = new[] {  -53f, 0f,  91.8f }, neighbor_indices = new[] { 0, 5, 1 } },
                }
            };
        }

        // ============================================================================================
        // Shared Assets (saved to disk before NewScene calls, loaded fresh per scene)
        // ============================================================================================

        private static void PrepareSharedAssets()
        {
            PanelSettings panel = AssetDatabase.LoadAssetAtPath<PanelSettings>($"{UiRoot}/PanelSettings.asset");
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, $"{PlagueData}/PanelSettings_Plague.asset");
            }
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0.5f;
            EditorUtility.SetDirty(panel);

            // Ensure Day & Eclipse lighting presets & URP VolumeProfiles look crisp and legible
            LightingPreset dayPreset = AssetDatabase.LoadAssetAtPath<LightingPreset>($"{DataRoot}/LightingPresets/LightingPreset_Day.asset");
            if (dayPreset != null)
            {
                dayPreset.sunColor = new Color(0.98f, 0.96f, 0.92f, 1f);
                dayPreset.sunIntensity = 1.42f;
                dayPreset.sunEulerAngles = new Vector3(50f, -30f, 0f);
                dayPreset.ambientSky = new Color(0.60f, 0.78f, 0.84f, 1f);
                dayPreset.ambientEquator = new Color(0.32f, 0.52f, 0.56f, 1f);
                dayPreset.ambientGround = new Color(0.14f, 0.21f, 0.22f, 1f);
                dayPreset.fogColor = new Color(0.22f, 0.42f, 0.47f, 1f);
                dayPreset.fogDensity = 0.0018f;
                EditorUtility.SetDirty(dayPreset);
            }

            LightingPreset eclipsePreset = AssetDatabase.LoadAssetAtPath<LightingPreset>($"{DataRoot}/LightingPresets/LightingPreset_Eclipse.asset");
            if (eclipsePreset != null)
            {
                eclipsePreset.sunColor = new Color(0.52f, 0.62f, 0.85f, 1f);
                eclipsePreset.sunIntensity = 0.52f;
                eclipsePreset.sunEulerAngles = new Vector3(34f, 35f, 0f);
                eclipsePreset.ambientSky = new Color(0.18f, 0.25f, 0.38f, 1f);
                eclipsePreset.ambientEquator = new Color(0.12f, 0.17f, 0.26f, 1f);
                eclipsePreset.ambientGround = new Color(0.08f, 0.11f, 0.17f, 1f);
                eclipsePreset.fogColor = new Color(0.055f, 0.088f, 0.165f, 1f);
                eclipsePreset.fogDensity = 0.002f;
                eclipsePreset.windowEmission = UmbraPalette.WindowGlowEclipse;
                eclipsePreset.windowEmissionIntensity = 2.1f;
                eclipsePreset.bloomEmissionMultiplier = 2.2f;
                EditorUtility.SetDirty(eclipsePreset);
            }

            ConfigureVolumeProfile($"{DataRoot}/LightingPresets/VolumeProfile_Day.asset", isEclipse: false);
            ConfigureVolumeProfile($"{DataRoot}/LightingPresets/VolumeProfile_Eclipse.asset", isEclipse: true);
            PrepareTmpFontAssets();

            Texture2D softHex = SaveTexture("Tex_SoftHex.png", MakeRadialSoft(128, 0.30f, 0.85f), TextureWrapMode.Clamp);
            Texture2D dash = SaveTexture("Tex_FlowDash.png", MakeDash(128, 16), TextureWrapMode.Repeat);
            Texture2D puff = SaveTexture("Tex_SoftPuff.png", MakeSoftPuff(64), TextureWrapMode.Clamp);
            Texture2D wave = SaveTexture("Tex_OceanWave.png", MakeOceanWave(256), TextureWrapMode.Repeat);
            Texture2D scanline = SaveTexture("Tex_HexScanline.png", MakeHexScanline(64, 128), TextureWrapMode.Repeat);

            SaveHexAuraMesh($"{PlagueData}/Mesh_HexAura.asset", 56.8f);
            SaveHexBarrierMesh($"{PlagueData}/Mesh_HexBarrierWall.asset", 58.4f, 14.5f);

            TransparentUnlit("Mat_SectorAura", softHex, Color.white);
            TransparentUnlit("Mat_TransmissionLine", dash, Color.white);
            TransparentUnlit("Mat_PlainGlow", null, Color.white);
            TransparentUnlit("Mat_VentPlume", puff, new Color(1f, 0.84f, 0.22f, 0.48f));
            TransparentUnlit("Mat_VentSteam", puff, new Color(1f, 0.82f, 0.28f, 0.65f));
            TransparentUnlit("Mat_RiverMist", puff, new Color(0.75f, 0.92f, 0.96f, 0.28f));
            TransparentUnlit("Mat_HexBarrierField", scanline, new Color(0.24f, 0.86f, 1f, 0.24f));
            TransparentUnlit("Mat_OceanShimmer", wave, new Color(0.32f, 0.84f, 0.88f, 0.14f));

            LitGlow("Mat_Bubble_Bio", new Color(1f, 0.55f, 0.15f), 3.6f);
            LitGlow("Mat_Bubble_Spread", new Color(0.65f, 0.38f, 1f), 3.6f);
            LitGlow("Mat_Bubble_Disrupt", new Color(0.25f, 0.72f, 1f), 3.6f);
            LitGlow("Mat_PurgeBeacon", new Color(0.27f, 0.88f, 1f), 4.0f);
            LitGlow("Mat_PodHull", new Color(0.92f, 0.94f, 0.96f), 0f);
            LitGlow("Mat_PodBand", new Color(1f, 0.7f, 0.25f), 2.5f);

            Material ocean = LitGlow("M_WaterDeep_Ocean", new Color(0.10f, 0.42f, 0.49f, 1f), 0f);
            ocean.SetFloat("_Smoothness", 0.82f);
            ocean.SetFloat("_Metallic", 0.08f);
            if (ocean.HasProperty("_BaseMap")) ocean.SetTexture("_BaseMap", wave);
            ocean.mainTexture = wave;
            EditorUtility.SetDirty(ocean);

            Material seaStack = LitGlow("Mat_Basalt_SeaStack", new Color(0.16f, 0.20f, 0.24f, 1f), 0f);
            seaStack.SetFloat("_Smoothness", 0.18f);
            EditorUtility.SetDirty(seaStack);

            string pmPath = $"{PlagueData}/PM_Bouncy.asset";
            PhysicsMaterial bouncy = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(pmPath);
            if (bouncy == null)
            {
                bouncy = new PhysicsMaterial("PM_Bouncy");
                AssetDatabase.CreateAsset(bouncy, pmPath);
            }
            bouncy.bounciness = 0.8f;
            bouncy.dynamicFriction = 0f;
            bouncy.staticFriction = 0f;
            bouncy.bounceCombine = PhysicsMaterialCombine.Maximum;
            bouncy.frictionCombine = PhysicsMaterialCombine.Minimum;
            EditorUtility.SetDirty(bouncy);

            AssetDatabase.SaveAssets();
        }

        private static Assets LoadAssets()
        {
            PanelSettings panel = AssetDatabase.LoadAssetAtPath<PanelSettings>($"{UiRoot}/PanelSettings.asset")
                               ?? AssetDatabase.LoadAssetAtPath<PanelSettings>($"{PlagueData}/PanelSettings_Plague.asset");
            return new Assets
            {
                Panel = panel,
                Theme = AssetDatabase.LoadAssetAtPath<StyleSheet>($"{UiRoot}/UmbraReach.uss"),
                DayLighting = AssetDatabase.LoadAssetAtPath<LightingPreset>($"{DataRoot}/LightingPresets/LightingPreset_Day.asset"),
                EclipseLighting = AssetDatabase.LoadAssetAtPath<LightingPreset>($"{DataRoot}/LightingPresets/LightingPreset_Eclipse.asset"),
                DayVolume = AssetDatabase.LoadAssetAtPath<VolumeProfile>($"{DataRoot}/LightingPresets/VolumeProfile_Day.asset"),
                EclipseVolume = AssetDatabase.LoadAssetAtPath<VolumeProfile>($"{DataRoot}/LightingPresets/VolumeProfile_Eclipse.asset"),
                SceneGlb = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsRoot}/scene1.glb"),
                ShuttleGlb = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsRoot}/props/Shuttle_Kestrel.glb"),
                HexAuraMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{PlagueData}/Mesh_HexAura.asset"),
                HexBarrierMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{PlagueData}/Mesh_HexBarrierWall.asset"),
                Aura = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_SectorAura.mat"),
                Line = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_TransmissionLine.mat"),
                Plain = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_PlainGlow.mat"),
                Plume = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_VentPlume.mat"),
                SteamParticle = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_VentSteam.mat"),
                MistParticle = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_RiverMist.mat"),
                BarrierField = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_HexBarrierField.mat"),
                OceanShimmer = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_OceanShimmer.mat"),
                BubbleBio = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_Bubble_Bio.mat"),
                BubbleSpread = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_Bubble_Spread.mat"),
                BubbleDisrupt = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_Bubble_Disrupt.mat"),
                PurgeHull = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_PurgeBeacon.mat"),
                PodHull = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_PodHull.mat"),
                PodBand = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_PodBand.mat"),
                Ocean = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/M_WaterDeep_Ocean.mat"),
                SeaStack = AssetDatabase.LoadAssetAtPath<Material>($"{PlagueData}/Mat_Basalt_SeaStack.mat"),
                Bouncy = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>($"{PlagueData}/PM_Bouncy.asset"),
            };
        }

        // ============================================================================================
        // Level: ColonyOutpost_Level1 (7-Hex Strategic Board)
        // ============================================================================================

        private static void BuildLevel(string path, HexLayoutFile layout)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Assets a = LoadAssets();

            // ---- Camera, lighting, post-processing ----
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 1200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.18f, 0.36f, 0.42f);
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            var camCtl = camGo.AddComponent<StrategicCameraController>();

            Light sun = CreateSun();
            Volume dayVol = CreateVolume("PostProcess_Day", a.DayVolume, 1f, 0f);
            Volume eclipseVol = CreateVolume("PostProcess_Eclipse", a.EclipseVolume, 0f, 1f);

            // ---- Core Systems ----
            var systems = new GameObject("--- SYSTEMS ---").transform;
            var cycle = Child<CycleManager>("CycleManager", systems);
            cycle.Configure(sun, dayVol, eclipseVol, a.DayLighting, a.EclipseLighting, 1f, false);
            Child<ProceduralAudioManager>("AudioManager", systems);
            var outbreak = Child<OutbreakManager>("OutbreakManager", systems);
            var phases = Child<PhaseQuestManager>("PhaseQuestManager", systems);
            Child<EvolutionTreeManager>("EvolutionTreeManager", systems);
            Child<InfectionRPGManager>("InfectionRPGManager", systems);
            var router = Child<ClickTargetRouter>("ClickTargetRouter", systems);
            var spawner = Child<BubbleSpawner>("BubbleSpawner", systems);
            spawner.SetMaterials(a.BubbleBio, a.BubbleSpread, a.BubbleDisrupt, a.Plain);
            Set(router, "cam", cam);

            // ---- Environment: 7-Hex scene1.glb + Ocean + Sea Stacks + River Mist ----
            var env = new GameObject("--- ENVIRONMENT ---").transform;
            Transform model = InstantiateBoard(a, env, "Scene1_GLB");

            int foundRoots = 0;
            foreach (string rootName in ExpectedGlbRoots)
            {
                if (FindExact(model, rootName) != null) foundRoots++;
                else Debug.LogWarning($"[UmbraReach] Expected GLB root node missing: {rootName}");
            }
            Debug.Log($"[UmbraReach] Verified {foundRoots}/{ExpectedGlbRoots.Length} 7-hex GLB root nodes.");

            Hide(model, "FlightPlane");
            Hide(model, "Shuttle_Kestrel");
            Hide(model, "PlayerSpawn_HangarRing");
            HideAll(model, "Prop_HazardVent_Plume");
            LiftSubmerged(model);
            MakeOceanBackdrop(env, a, includeMist: true);

            var groundProbe = new GroundProbe(model);

            // ---- Board: 7 Hex Sectors + Hex Perimeter Rings + 12 Curved Transmission Arcs ----
            var board = new GameObject("--- BOARD ---").transform;
            int hexCount = layout.hexes.Length;
            var sectors = new SectorNode[hexCount];
            var hexNodes = new Transform[hexCount];
            float hexR = layout.circumradius_m > 10f ? layout.circumradius_m : 60f;

            for (int i = 0; i < hexCount; i++)
            {
                HexLayoutEntry entry = layout.hexes[i];
                Transform glbHex = FindExact(model, entry.node_name);
                hexNodes[i] = glbHex;

                Vector2 centerXZ;
                if (entry.unity_gltfast_xyz != null && entry.unity_gltfast_xyz.Length >= 3)
                    centerXZ = new Vector2(entry.unity_gltfast_xyz[0], entry.unity_gltfast_xyz[2]);
                else if (glbHex != null)
                    centerXZ = new Vector2(glbHex.position.x, glbHex.position.z);
                else
                    centerXZ = Vector2.zero;

                bool isCore = entry.index == 0 || entry.node_name == "Hex_0_Center";
                string displayName = isCore ? "Core Citadel" : entry.sector_label;

                var go = new GameObject($"Hex{entry.index}_{displayName.Replace(" ", "")}");
                go.transform.SetParent(board, false);
                go.transform.position = new Vector3(centerXZ.x, 0f, centerXZ.y);

                var node = go.AddComponent<SectorNode>();
                node.sectorIndex = entry.index;
                node.hexNodeName = entry.node_name;
                node.sectorName = displayName;
                node.AssignDefaultBiome();
                node.centerXZ = centerXZ;
                node.isHex = true;
                node.hexCircumradius = hexR;
                node.sizeXZ = new Vector2(layout.flat_to_flat_m, layout.vertex_to_vertex_m);
                node.isCore = isCore;
                node.groundY = groundProbe.HexGround(centerXZ, hexR);
                node.badgeHeight = node.groundY + 11f;

                // Subtle ground-hugging hexagonal tint overlay (replaces harsh flat rectangles)
                var aura = new GameObject("HexAura");
                aura.transform.SetParent(go.transform, false);
                aura.transform.position = new Vector3(centerXZ.x, node.groundY + 0.35f, centerXZ.y);
                var mf = aura.AddComponent<MeshFilter>();
                mf.sharedMesh = a.HexAuraMesh;
                var ar = aura.AddComponent<MeshRenderer>();
                ar.sharedMaterial = a.Aura;
                ar.shadowCastingMode = ShadowCastingMode.Off;
                ar.receiveShadows = false;
                node.auraRenderer = ar;

                // Sleek slightly inset ground-hugging hexagonal perimeter ring
                GameObject ringGo = MakeHexLine($"HexRing_{entry.index}", go.transform, centerXZ, hexR - 2.4f, node.groundY + 0.65f, a.Plain, new Color(0.37f, 0.83f, 0.79f, 0.35f), 1.45f);
                node.hexRingRenderer = ringGo.GetComponent<LineRenderer>();

                sectors[i] = node;
            }

            // Register Bloom props into their containing hex
            var blooms = FindAllContaining(model, "Bloom");
            foreach (Transform b in blooms)
            {
                SectorNode owner = SectorAt(sectors, b.position);
                if (owner != null && !owner.bloomProps.Contains(b)) owner.bloomProps.Add(b);
            }

            // Build all 12 undirected neighbor edges from hex_layout.json
            int linkCount = 0;
            for (int i = 0; i < hexCount; i++)
            {
                HexLayoutEntry entry = layout.hexes[i];
                if (entry.neighbor_indices == null) continue;
                foreach (int nbIdx in entry.neighbor_indices)
                {
                    if (nbIdx < 0 || nbIdx >= hexCount || nbIdx == i) continue;
                    SectorNode p = sectors[i], q = sectors[nbIdx];
                    if (!p.neighbors.Contains(q)) p.neighbors.Add(q);
                    if (!q.neighbors.Contains(p)) q.neighbors.Add(p);

                    if (i < nbIdx)
                    {
                        var lineGo = new GameObject($"Link_H{p.sectorIndex}_H{q.sectorIndex}");
                        lineGo.transform.SetParent(board, false);
                        var lr = lineGo.AddComponent<LineRenderer>();
                        lr.sharedMaterial = a.Line;
                        lr.textureMode = LineTextureMode.Tile;
                        lr.alignment = LineAlignment.View;
                        lr.numCapVertices = 4;
                        lr.shadowCastingMode = ShadowCastingMode.Off;
                        lr.receiveShadows = false;
                        lr.widthMultiplier = 1.4f;
                        var tl = lineGo.AddComponent<TransmissionLine>();
                        tl.a = p; tl.b = q;
                        linkCount++;
                    }
                }
            }
            groundProbe.Dispose();
            Set(outbreak, "sectors", sectors);
            Set(outbreak, "cycle", cycle);
            Debug.Log($"[UmbraReach] Wired {sectors.Length} hex sectors, {linkCount} transmission links, {blooms.Count} Bloom props.");

            SectorNode coreHex = sectors[0];      // Hex_0_Center
            SectorNode eastHex = sectors[1];      // Hex_1_East (Purge Shuttle Launch Hub)
            SectorNode relayHex = sectors[2];     // Hex_2_NE   (Relay Console)
            SectorNode docksHex = sectors[5];     // Hex_5_SW   (Synced Barrier Gate)
            SectorNode ventsHex = sectors[6];     // Hex_6_SE   (7 Hazard Vents)

            // ---- Wide 60° strategic diorama camera framing all 7 hexes ----
            // Hex_2_NE and Hex_3_NW sit at -Z, Hex_1_East at -X => yaw 180° matches hex_day.png orientation cleanly!
            camCtl.Configure(new Vector3(0f, 6f, 0f), 180f, 152f);

            // ---- Interactables: Hex_0 Quarantine Barrier (+ synced Prop_BarrierGate.01 on Hex_5_SW) & Hex_2 Relay Console ----
            var inter = new GameObject("--- INTERACTABLES ---").transform;

            Transform gateNode = FindExact(model, "Prop_BarrierGate") ?? NewAt("QuarantineGate", inter, new Vector3(coreHex.centerXZ.x, coreHex.groundY + 1f, coreHex.centerXZ.y));
            Transform field = Find(gateNode, "Prop_BarrierGate_Field") ?? FindExact(model, "Prop_BarrierGate_Field");
            if (field == null)
            {
                var f = GameObject.CreatePrimitive(PrimitiveType.Cube);
                f.name = "QuarantineField";
                UnityEngine.Object.DestroyImmediate(f.GetComponent<Collider>());
                f.transform.SetParent(gateNode, false);
                f.transform.localPosition = new Vector3(0f, 3f, 0f);
                f.transform.localScale = new Vector3(10f, 7f, 0.5f);
                f.GetComponent<Renderer>().sharedMaterial = a.PurgeHull;
                field = f.transform;
            }

            // Secondary synced gate on Hex_5_SW (Prop_BarrierGate.01)
            Transform dockGate = FindExact(model, "Prop_BarrierGate.01");
            Transform dockField = dockGate != null ? (Find(dockGate, "Prop_BarrierGate_Field") ?? FindExact(model, "Prop_BarrierGate_Field.01")) : FindExact(model, "Prop_BarrierGate_Field.01");
            Light dockLight = dockGate != null ? MakeLight("SecondaryGateLight", dockGate, new Vector3(0f, 5f, 0f), new Color(0.27f, 0.88f, 1f), 4f, 22f) : null;
            BeaconRing dockBeacon = dockGate != null ? MakeBeacon("SecondaryGateBeacon", dockGate, a, new Color(0.27f, 0.88f, 1f, 0.75f), 9f, 0.8f) : null;

            var gate = gateNode.gameObject.AddComponent<QuarantineGate>();
            // Cylindrical quarantine blocker sealing Hex_0_Center until Stage 2 completes
            var blockerGo = new GameObject("QuarantineBlocker_Hex0");
            blockerGo.transform.SetParent(inter, false);
            blockerGo.transform.position = new Vector3(coreHex.centerXZ.x, PlaneY, coreHex.centerXZ.y);
            blockerGo.layer = Layer("Boundary");
            var blocker = blockerGo.AddComponent<CapsuleCollider>();
            blocker.radius = hexR * 0.84f;
            blocker.height = 48f;
            blocker.sharedMaterial = a.Bouncy;

            // Pulsing hexagonal Quarantine Barrier ring + sleek translucent scanline force-field wall sealing Hex_0_Center
            GameObject perimeter = MakeHexLine("QuarantineHexBarrier", inter, coreHex.centerXZ, hexR - 1.2f, coreHex.groundY + 2.2f, a.Line, new Color(0.24f, 0.88f, 1f, 0.82f), 2.4f);
            perimeter.GetComponent<LineRenderer>().textureMode = LineTextureMode.Tile;

            var domeGo = new GameObject("QuarantineHexForceField");
            domeGo.transform.SetParent(inter, false);
            domeGo.transform.position = new Vector3(coreHex.centerXZ.x, coreHex.groundY + 0.4f, coreHex.centerXZ.y);
            var domeMf = domeGo.AddComponent<MeshFilter>();
            domeMf.sharedMesh = a.HexBarrierMesh;
            var domeMr = domeGo.AddComponent<MeshRenderer>();
            domeMr.sharedMaterial = a.BarrierField;
            domeMr.shadowCastingMode = ShadowCastingMode.Off;
            domeMr.receiveShadows = false;

            Light gateLight = MakeLight("GateLight", gateNode, new Vector3(0f, 5f, 0f), new Color(0.27f, 0.88f, 1f), 4.5f, 24f);
            Set(gate, "field", field);
            Set(gate, "hexDomeRenderer", domeMr);
            Set(gate, "blocker", blocker);
            Set(gate, "fieldLight", gateLight);
            Set(gate, "perimeter", perimeter);
            Set(gate, "beacon", MakeBeacon("GateBeacon", gateNode, a, new Color(0.27f, 0.88f, 1f, 0.85f), 11f, 0.9f));
            if (dockField != null) Set(gate, "secondaryField", dockField);
            if (dockLight != null) Set(gate, "secondaryLight", dockLight);
            if (dockBeacon != null) Set(gate, "secondaryBeacon", dockBeacon);

            // Stage 2 Target: Prop_RelayConsole on Hex_2_NE + subtle Stage 2 directional cue arc
            Transform consoleNode = (hexNodes[2] != null ? Find(hexNodes[2], "Prop_RelayConsole") : null)
                                 ?? Find(model, "Prop_RelayConsole")
                                 ?? NewAt("RelayConsole_Hex2", inter, new Vector3(relayHex.centerXZ.x, relayHex.groundY + 1f, relayHex.centerXZ.y));
            LineRenderer stage2Cue = MakeStage2CueArc(inter, new Vector3(coreHex.centerXZ.x, coreHex.groundY + 14f, coreHex.centerXZ.y), consoleNode.position + Vector3.up * 6f, a.Line);
            Set(gate, "stage2CueArc", stage2Cue);
            var consoleCol = consoleNode.gameObject.AddComponent<BoxCollider>();
            consoleCol.isTrigger = true;
            consoleCol.center = new Vector3(0f, 5f, 0f);
            consoleCol.size = new Vector3(16f, 16f, 16f);
            var console = consoleNode.gameObject.AddComponent<RelayConsoleSwitch>();
            Light consoleLight = MakeLight("StatusLight", consoleNode, new Vector3(0f, 6f, 0f), Color.red, 4f, 24f);
            Set(console, "gate", gate);
            Set(console, "statusLight", consoleLight);
            Set(console, "beacon", MakeBeacon("ConsoleBeacon", consoleNode, a, new Color(1f, 0.3f, 0.3f, 0.45f), 12f, 1.1f));
            Set(phases, "relayConsole", console);
            Set(phases, "quarantineGate", gate);

            // ---- Hazards: 7 Timed Yellow Purge Vents on Hex_6_SE with subtle steam particle plumes ----
            var vents = FindAllContaining(hexNodes[6] != null ? hexNodes[6] : model, "HazardVent")
                .FindAll(t => !t.name.Contains("Plume"));
            if (vents.Count == 0)
            {
                for (int i = 0; i < 7; i++)
                {
                    float ang = i * Mathf.PI * 2f / 7f;
                    float rad = i == 0 ? 0f : 26f;
                    vents.Add(NewAt($"Hex6_HazardVent_{i:00}", inter, new Vector3(ventsHex.centerXZ.x + Mathf.Cos(ang) * rad, ventsHex.groundY + 0.4f, ventsHex.centerXZ.y + Mathf.Sin(ang) * rad)));
                }
            }
            foreach (Transform v in vents)
            {
                SectorNode s = SectorAt(sectors, v.position) ?? ventsHex;
                var cap = v.gameObject.AddComponent<CapsuleCollider>();
                cap.isTrigger = true;
                cap.center = new Vector3(0f, Mathf.Max(2f, PlaneY - v.position.y), 0f);
                cap.radius = 5.5f;
                cap.height = 18f;

                ParticleSystem steam = CreateVentSteamParticles(v, a.SteamParticle);
                Light warn = MakeLight("WarnLight", v, new Vector3(0f, 4f, 0f), new Color(1f, 0.82f, 0.22f), 0f, 18f);
                var vent = v.gameObject.AddComponent<HazardVent>();
                vent.Configure(s, null, warn, vents.Count, steam);
            }
            Debug.Log($"[UmbraReach] Wired {vents.Count} timed steam Purge Vents on {ventsHex.hexNodeName}.");

            // ---- Enemies: Hunter Drones + Purge Shuttle Launch Hub on Hex_1_East ----
            var enemies = new GameObject("--- ENEMIES ---").transform;
            var drones = FindAllContaining(model, "WardenDrone");
            Vector3[] droneFallback =
            {
                new Vector3(eastHex.centerXZ.x, PlaneY, eastHex.centerXZ.y),
                new Vector3(relayHex.centerXZ.x, PlaneY, relayHex.centerXZ.y),
                new Vector3(sectors[3].centerXZ.x, PlaneY, sectors[3].centerXZ.y),
                new Vector3(docksHex.centerXZ.x, PlaneY, docksHex.centerXZ.y),
                new Vector3(ventsHex.centerXZ.x, PlaneY, ventsHex.centerXZ.y),
            };
            for (int i = drones.Count; i < 4; i++) drones.Add(MakeFallbackDrone(enemies, droneFallback[i]));
            for (int i = 0; i < drones.Count; i++)
            {
                GameObject d = drones[i].gameObject;
                d.name = $"HunterDrone_{i + 1}";
                SetLayerRecursive(d, Layer("Enemy"));
                Vector3 p = d.transform.position;
                // Keep starting drones outside sealed Hex_0_Center
                if (coreHex.Contains(p)) p = droneFallback[i % droneFallback.Length];
                d.transform.position = new Vector3(p.x, PlaneY, p.z);
                if (d.transform.localScale.x < 1.5f) d.transform.localScale *= 1.8f;

                var rb = d.AddComponent<Rigidbody>();
                rb.mass = 3f;
                var sc = d.AddComponent<SphereCollider>();
                sc.radius = 3.2f;
                sc.sharedMaterial = a.Bouncy;

                var beamGo = new GameObject("SuppressBeam");
                beamGo.transform.SetParent(d.transform, false);
                var beam = beamGo.AddComponent<LineRenderer>();
                beam.sharedMaterial = a.Plain;
                beam.positionCount = 2;
                beam.widthMultiplier = 2.0f;
                beam.shadowCastingMode = ShadowCastingMode.Off;
                beam.enabled = false;

                var ai = d.AddComponent<HunterDroneAI>();
                ai.Configure(i, PlaneY, beam);
            }

            Transform pad = (hexNodes[1] != null ? Find(hexNodes[1], "Hex1_LandingPad_Main") : null)
                         ?? Find(model, "Hex1_LandingPad")
                         ?? Find(model, "Prop_LandingPad");
            Vector3 hubPos = pad != null ? pad.position : new Vector3(eastHex.centerXZ.x, eastHex.groundY + 1f, eastHex.centerXZ.y);
            var fleetGo = new GameObject("PurgeHub_Launcher");
            fleetGo.transform.SetParent(enemies, false);
            fleetGo.transform.position = hubPos;
            var fleet = fleetGo.AddComponent<PurgeFleetLauncher>();
            fleet.Configure(a.ShuttleGlb, a.Plain, a.PurgeHull);
            Set(fleet, "cruiseHeight", ShuttleY);
            MakeLight("PurgeHubBeacon", fleetGo.transform, new Vector3(0f, 5f, 0f), new Color(0.27f, 0.88f, 1f), 5f, 30f);
            MakeBeacon("PurgeHubRing", fleetGo.transform, a, new Color(0.27f, 0.88f, 1f, 0.65f), 14f, 0.9f);
            Debug.Log($"[UmbraReach] Wired {drones.Count} Hunter Drones and Purge Hub on Hex_1_East at {hubPos}.");

            // ---- Keyboard Command Reticle + 7 Drifting Supply Pods + Outer Walls ----
            var units = new GameObject("--- UNITS ---").transform;
            var retGo = new GameObject("CommandReticle");
            retGo.transform.SetParent(units, false);
            retGo.transform.position = new Vector3(eastHex.centerXZ.x * 0.65f, PlaneY, eastHex.centerXZ.y);
            retGo.layer = Layer("Shuttle");
            retGo.tag = "Player";
            retGo.AddComponent<Rigidbody>();
            var solid = retGo.AddComponent<SphereCollider>();
            solid.radius = 4.5f;
            solid.sharedMaterial = a.Bouncy;
            var trigGo = new GameObject("HoverTrigger");
            trigGo.transform.SetParent(retGo.transform, false);
            trigGo.layer = Layer("Shuttle");
            var trig = trigGo.AddComponent<SphereCollider>();
            trig.isTrigger = true;
            trig.radius = 8.5f;
            var reticle = retGo.AddComponent<CommandReticleController>();
            reticle.Configure(52f, BoundsMin, BoundsMax, PlaneY, a.Plain, camGo.transform);

            Vector2[] podSpots =
            {
                new Vector2(-98f,  22f),
                new Vector2(-58f, -72f),
                new Vector2( 58f, -72f),
                new Vector2( 98f, -18f),
                new Vector2( 62f,  74f),
                new Vector2(-62f,  74f),
                new Vector2(  0f,  96f),
            };
            for (int i = 0; i < podSpots.Length; i++) MakePod(units, new Vector3(podSpots[i].x, PlaneY, podSpots[i].y), i, a);
            MakeBoardWalls(units, a);

            // ---- UI Toolkit Screens ----
            var ui = new GameObject("--- UI ---").transform;
            var hud = UIDoc<PlagueHUDController>("UI_HUD", ui, a, 0);
            hud.SetReferences(a.Theme, cam, reticle);
            var fx = UIDoc<PlagueFeedbackFX>("UI_FeedbackFX", ui, a, 5);
            fx.Configure(a.Theme, cam, a.Plain);
            var events = UIDoc<ColonyEventManager>("UI_ColonyEvents", ui, a, 8);
            events.SetTheme(a.Theme);
            var evo = UIDoc<EvolutionTreeUI>("UI_EvolutionTree", ui, a, 10);
            evo.SetTheme(a.Theme);
            var rpg = UIDoc<RPGDialogueUI>("UI_RPGDialogue", ui, a, 15);
            rpg.SetTheme(a.Theme);
            var tut = UIDoc<TutorialController>("UI_Tutorial", ui, a, 20);
            tut.SetReferences(a.Theme, cam, console.transform);

            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), path);
        }

        // ============================================================================================
        // MainMenu + EndScreen (full 7-hex diorama framed cleanly)
        // ============================================================================================

        private static void BuildMainMenu(string path)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Assets a = LoadAssets();

            BackdropCamera(152f, eclipse: false);
            Light sun = CreateSun();
            Volume d = CreateVolume("PostProcess_Day", a.DayVolume, 1f, 0f);
            Volume e = CreateVolume("PostProcess_Eclipse", a.EclipseVolume, 0f, 1f);

            var turntable = new GameObject("Turntable").transform;
            Transform model = InstantiateBoard(a, turntable, "MenuDiorama");
            Hide(model, "FlightPlane");
            Hide(model, "PlayerSpawn_HangarRing");
            HideAll(model, "Prop_HazardVent_Plume");
            LiftSubmerged(model);

            var env = new GameObject("--- ENVIRONMENT ---").transform;
            MakeOceanBackdrop(env, a, includeMist: true);

            var cycle = new GameObject("CycleManager").AddComponent<CycleManager>();
            cycle.Configure(sun, d, e, a.DayLighting, a.EclipseLighting, 4f, true);
            new GameObject("AudioManager").AddComponent<ProceduralAudioManager>();

            var menu = UIDoc<PlagueMainMenu>("UI_MainMenu", null, a, 0);
            menu.Configure(a.Theme, turntable);

            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), path);
        }

        private static void BuildEndScreen(string path)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Assets a = LoadAssets();

            BackdropCamera(146f, eclipse: true);
            Light sun = CreateSun();
            Volume d = CreateVolume("PostProcess_Day", a.DayVolume, 0f, 0f);
            Volume e = CreateVolume("PostProcess_Eclipse", a.EclipseVolume, 1f, 1f);

            var backdrop = new GameObject("EndBackdrop").transform;
            Transform model = InstantiateBoard(a, backdrop, "EndDiorama");
            Hide(model, "FlightPlane");
            Hide(model, "PlayerSpawn_HangarRing");
            HideAll(model, "Prop_HazardVent_Plume");
            LiftSubmerged(model);

            var env = new GameObject("--- ENVIRONMENT ---").transform;
            MakeOceanBackdrop(env, a, includeMist: false);

            var cycle = new GameObject("CycleManager").AddComponent<CycleManager>();
            cycle.Configure(sun, d, e, a.DayLighting, a.EclipseLighting, 1f, true);
            new GameObject("AudioManager").AddComponent<ProceduralAudioManager>();

            var end = UIDoc<PlagueEndScreen>("UI_EndScreen", null, a, 0);
            end.SetTheme(a.Theme);

            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), path);
        }

        private static Camera BackdropCamera(float size, bool eclipse = false)
        {
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = size;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 1200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = eclipse ? new Color(0.055f, 0.088f, 0.165f) : new Color(0.18f, 0.36f, 0.42f);
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            Quaternion rot = Quaternion.Euler(56f, 180f, 0f);
            camGo.transform.rotation = rot;
            camGo.transform.position = new Vector3(0f, 6f, 0f) + rot * Vector3.back * 280f;
            return cam;
        }

        // ============================================================================================
        // Ocean Backdrop, Distant Sea Stacks & River Mist (eliminates black void)
        // ============================================================================================

        private static void MakeOceanBackdrop(Transform parent, Assets a, bool includeMist)
        {
            var ocean = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ocean.name = "Ocean_Extended";
            UnityEngine.Object.DestroyImmediate(ocean.GetComponent<Collider>());
            ocean.transform.SetParent(parent, false);
            ocean.transform.position = new Vector3(0f, -0.35f, 0f);
            ocean.transform.localScale = new Vector3(280f, 1f, 280f);   // 2.8 km animated turquoise sea
            var r = ocean.GetComponent<MeshRenderer>();
            r.sharedMaterial = a.Ocean;
            r.shadowCastingMode = ShadowCastingMode.Off;
            ocean.AddComponent<OceanScroller>().Configure(new Vector2(0.011f, 0.007f), new Vector2(44f, 44f), 0.03f);

            // Second counter-drifting translucent wave shimmer layer for rich dual-layer water motion
            if (a.OceanShimmer != null)
            {
                var shimmer = GameObject.CreatePrimitive(PrimitiveType.Plane);
                shimmer.name = "Ocean_WaveShimmer";
                UnityEngine.Object.DestroyImmediate(shimmer.GetComponent<Collider>());
                shimmer.transform.SetParent(parent, false);
                shimmer.transform.position = new Vector3(0f, -0.18f, 0f);
                shimmer.transform.localScale = new Vector3(260f, 1f, 260f);
                var sr2 = shimmer.GetComponent<MeshRenderer>();
                sr2.sharedMaterial = a.OceanShimmer;
                sr2.shadowCastingMode = ShadowCastingMode.Off;
                sr2.receiveShadows = false;
                shimmer.AddComponent<OceanScroller>().Configure(new Vector2(-0.008f, 0.013f), new Vector2(28f, 28f), 0.04f);
            }

            // Distant low-poly basalt sea stacks fading into the Day/Eclipse horizon fog
            var stacksRoot = new GameObject("Distant_SeaStacks").transform;
            stacksRoot.SetParent(parent, false);
            var rng = new System.Random(1042);
            for (int i = 0; i < 18; i++)
            {
                float angle = (i / 18f) * Mathf.PI * 2f + (float)(rng.NextDouble() * 0.22 - 0.11);
                float dist = 215f + (float)rng.NextDouble() * 140f;
                float radius = 10f + (float)rng.NextDouble() * 18f;
                float height = 10f + (float)rng.NextDouble() * 26f;

                var stack = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                stack.name = $"SeaStack_{i + 1:00}";
                UnityEngine.Object.DestroyImmediate(stack.GetComponent<Collider>());
                stack.transform.SetParent(stacksRoot, false);
                stack.transform.position = new Vector3(Mathf.Cos(angle) * dist, height * 0.42f - 1.5f, Mathf.Sin(angle) * dist);
                stack.transform.rotation = Quaternion.Euler((float)(rng.NextDouble() * 8 - 4), (float)(rng.NextDouble() * 360), (float)(rng.NextDouble() * 8 - 4));
                stack.transform.localScale = new Vector3(radius * 1.4f, height * 0.5f, radius * 1.1f);
                var sr = stack.GetComponent<MeshRenderer>();
                sr.sharedMaterial = a.SeaStack;
                sr.shadowCastingMode = ShadowCastingMode.Off;
            }

            if (includeMist && a.MistParticle != null)
            {
                CreateRiverMistParticles(parent, new Vector3(12f, 2.5f, 8f), new Vector3(72f, 2f, 34f), a.MistParticle, "RiverMist_Center");
                CreateRiverMistParticles(parent, new Vector3(95f, 2.2f, 6f), new Vector3(45f, 2f, 36f), a.MistParticle, "RiverMist_WestInlet");
                CreateAmbientSporeMotes(parent, a.MistParticle);
            }
        }

        private static void PrepareTmpFontAssets()
        {
            const string fontsDir = "Assets/_Project/Fonts";
            EnsureFolder(fontsDir);

            TMP_FontAsset noto = CreateOrLoadTmpSdf("Assets/_Project/Resources/Fonts/NotoSans-Regular.ttf", $"{fontsDir}/NotoSans_SDF.asset", null);
            TMP_FontAsset notoBold = CreateOrLoadTmpSdf("Assets/_Project/Resources/Fonts/NotoSans-Bold.ttf", $"{fontsDir}/NotoSansBold_SDF.asset", noto != null ? new[] { noto } : null);
            var fallbacks = new List<TMP_FontAsset>();
            if (notoBold != null) fallbacks.Add(notoBold);
            if (noto != null) fallbacks.Add(noto);
            TMP_FontAsset[] fb = fallbacks.Count > 0 ? fallbacks.ToArray() : null;

            CreateOrLoadTmpSdf($"{fontsDir}/Kenney Future.ttf", $"{fontsDir}/KenneyFuture_SDF.asset", fb);
            CreateOrLoadTmpSdf($"{fontsDir}/Kenney Future Narrow.ttf", $"{fontsDir}/KenneyFutureNarrow_SDF.asset", fb);
        }

        private static TMP_FontAsset CreateOrLoadTmpSdf(string sourceFontPath, string assetPath, TMP_FontAsset[] fallbacks)
        {
            Font src = AssetDatabase.LoadAssetAtPath<Font>(sourceFontPath);
            if (src == null) return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);

            TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null)
            {
                if (fallbacks != null && fallbacks.Length > 0)
                {
                    existing.fallbackFontAssetTable = new List<TMP_FontAsset>(fallbacks);
                    EditorUtility.SetDirty(existing);
                }
                return existing;
            }

            TMP_FontAsset sdf = TMP_FontAsset.CreateFontAsset(src, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            if (sdf == null) return null;
            sdf.name = Path.GetFileNameWithoutExtension(assetPath);
            if (fallbacks != null && fallbacks.Length > 0)
                sdf.fallbackFontAssetTable = new List<TMP_FontAsset>(fallbacks);

            AssetDatabase.CreateAsset(sdf, assetPath);
            if (sdf.material != null) AssetDatabase.AddObjectToAsset(sdf.material, sdf);
            if (sdf.atlasTexture != null) AssetDatabase.AddObjectToAsset(sdf.atlasTexture, sdf);
            EditorUtility.SetDirty(sdf);
            return sdf;
        }

        private static void ConfigureVolumeProfile(string assetPath, bool isEclipse)
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(assetPath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, assetPath);
            }

            // Clean any null/corrupt sub-components from earlier serialization
            profile.components.RemoveAll(c => c == null);
            foreach (UnityEngine.Object sub in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                if (sub != null && sub != profile && sub is VolumeComponent vc && !profile.components.Contains(vc))
                    UnityEngine.Object.DestroyImmediate(sub, true);
            }

            T GetOrAdd<T>() where T : VolumeComponent
            {
                if (profile.TryGet<T>(out T existing)) return existing;
                T added = ScriptableObject.CreateInstance<T>();
                added.name = typeof(T).Name;
                added.active = true;
                profile.components.Add(added);
                AssetDatabase.AddObjectToAsset(added, profile);
                return added;
            }

            var tone = GetOrAdd<Tonemapping>();
            tone.mode.overrideState = true;
            tone.mode.value = TonemappingMode.ACES;

            var bloom = GetOrAdd<Bloom>();
            bloom.threshold.overrideState = true;
            bloom.threshold.value = isEclipse ? 1.05f : 1.12f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = isEclipse ? 0.52f : 0.26f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = isEclipse ? 0.65f : 0.58f;

            var vig = GetOrAdd<Vignette>();
            vig.intensity.overrideState = true;
            vig.intensity.value = isEclipse ? 0.25f : 0.15f;
            vig.smoothness.overrideState = true;
            vig.smoothness.value = 0.48f;

            var color = GetOrAdd<ColorAdjustments>();
            color.postExposure.overrideState = true;
            color.postExposure.value = isEclipse ? 0.04f : 0.06f;
            color.contrast.overrideState = true;
            color.contrast.value = isEclipse ? 9f : 7f;
            color.saturation.overrideState = true;
            color.saturation.value = isEclipse ? 10f : 6f;
            color.colorFilter.overrideState = true;
            color.colorFilter.value = isEclipse ? new Color(0.90f, 0.94f, 1.0f, 1f) : Color.white;

            EditorUtility.SetDirty(profile);
        }

        private static void CreateAmbientSporeMotes(Transform parent, Material mat)
        {
            var go = new GameObject("AmbientSporeMotes_FX");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(0f, 16f, 0f);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.playOnAwake = true;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 14f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.4f, 3.2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.74f, 0.62f, 1f, 0.22f), new Color(0.45f, 0.92f, 0.96f, 0.18f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 60;

            var em = ps.emission;
            em.rateOverTime = 5.5f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(280f, 18f, 260f);

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.45f, 0.4f), new GradientAlphaKey(0f, 1f) }
            );
            colLife.color = new ParticleSystem.MinMaxGradient(grad);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
        }

        private static LineRenderer MakeStage2CueArc(Transform parent, Vector3 start, Vector3 end, Material mat)
        {
            var go = new GameObject("Stage2_RelayCueArc");
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = mat;
            lr.textureMode = LineTextureMode.Tile;
            lr.alignment = LineAlignment.View;
            lr.useWorldSpace = true;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            const int seg = 24;
            lr.positionCount = seg + 1;
            Vector3 mid = (start + end) * 0.5f + Vector3.up * 22f;
            for (int i = 0; i <= seg; i++)
                lr.SetPosition(i, PlagueUtil.Bezier(start, mid, end, i / (float)seg));
            lr.widthMultiplier = 1.8f;
            lr.enabled = false;
            return lr;
        }

        private static void SaveHexBarrierMesh(string assetPath, float radius, float height)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            Mesh m = existing != null ? existing : new Mesh { name = "Mesh_HexBarrierWall" };
            m.Clear();

            // 6 vertical translucent quads around the pointy-top hex perimeter (double-sided via Cull=Off)
            var verts = new Vector3[24];
            var uvs = new Vector2[24];
            var tris = new int[36];
            for (int i = 0; i < 6; i++)
            {
                float a0 = (30f + i * 60f) * Mathf.Deg2Rad;
                float a1 = (30f + ((i + 1) % 6) * 60f) * Mathf.Deg2Rad;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);
                int vi = i * 4;
                verts[vi + 0] = p0;
                verts[vi + 1] = p1;
                verts[vi + 2] = p1 + Vector3.up * height;
                verts[vi + 3] = p0 + Vector3.up * height;
                uvs[vi + 0] = new Vector2(0f, 0f);
                uvs[vi + 1] = new Vector2(1f, 0f);
                uvs[vi + 2] = new Vector2(1f, 1f);
                uvs[vi + 3] = new Vector2(0f, 1f);
                int ti = i * 6;
                tris[ti + 0] = vi + 0; tris[ti + 1] = vi + 1; tris[ti + 2] = vi + 2;
                tris[ti + 3] = vi + 0; tris[ti + 4] = vi + 2; tris[ti + 5] = vi + 3;
            }
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();

            if (existing == null) AssetDatabase.CreateAsset(m, assetPath);
            EditorUtility.SetDirty(m);
        }

        private static Texture2D MakeHexScanline(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)h;
                float scan = 0.45f + 0.55f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(v * Mathf.PI * 16f), 4f);
                float baseGlow = Mathf.Pow(1f - v, 1.35f) * 0.9f + 0.15f;
                float topRim = Mathf.Exp(-Mathf.Pow((v - 0.96f) / 0.03f, 2f)) * 0.95f;
                float a = Mathf.Clamp01(scan * baseGlow + topRim);
                for (int x = 0; x < w; x++)
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            t.Apply();
            return t;
        }

        private static ParticleSystem CreateVentSteamParticles(Transform parent, Material mat)
        {
            var go = new GameObject("VentSteam_FX");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.8f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.duration = 3f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(7f, 12f);
            main.startSize = new ParticleSystem.MinMaxCurve(3.5f, 6.5f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.88f, 0.3f, 0.52f), new Color(1f, 0.65f, 0.18f, 0.38f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;

            var em = ps.emission;
            em.rateOverTime = 14f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 14f;
            shape.radius = 2.2f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.9f, 0.35f), 0f), new GradientColorKey(new Color(1f, 0.68f, 0.22f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.6f, 0.2f), new GradientAlphaKey(0f, 1f) }
            );
            colLife.color = new ParticleSystem.MinMaxGradient(grad);

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.65f, 1f, 1.85f));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            return ps;
        }

        private static void CreateRiverMistParticles(Transform parent, Vector3 pos, Vector3 boxScale, Material mat, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.playOnAwake = true;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.0f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(12f, 22f);
            main.startColor = new Color(0.75f, 0.93f, 0.96f, 0.16f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 28;

            var em = ps.emission;
            em.rateOverTime = 3.2f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = boxScale;

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.22f, 0.45f), new GradientAlphaKey(0f, 1f) }
            );
            colLife.color = new ParticleSystem.MinMaxGradient(grad);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
        }

        // ============================================================================================
        // Procedural Hex Meshes, Materials & Textures
        // ============================================================================================

        private static void SaveHexAuraMesh(string assetPath, float radius)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            Mesh m = existing != null ? existing : new Mesh { name = "Mesh_HexAura" };
            m.Clear();

            var verts = new Vector3[7];
            var uvs = new Vector2[7];
            var tris = new int[18];
            verts[0] = Vector3.zero;
            uvs[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < 6; i++)
            {
                float rad = (30f + i * 60f) * Mathf.Deg2Rad;
                float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
                verts[i + 1] = new Vector3(c * radius, 0f, s * radius);
                uvs[i + 1] = new Vector2(0.5f + c * 0.5f, 0.5f + s * 0.5f);
                tris[i * 3 + 0] = 0;
                tris[i * 3 + 1] = ((i + 1) % 6) + 1;
                tris[i * 3 + 2] = i + 1;
            }
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();

            if (existing == null) AssetDatabase.CreateAsset(m, assetPath);
            EditorUtility.SetDirty(m);
        }

        private static GameObject MakeHexLine(string name, Transform parent, Vector2 center, float radius, float y, Material mat, Color color, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = mat;
            lr.loop = true;
            lr.useWorldSpace = true;
            lr.alignment = LineAlignment.View;
            lr.positionCount = 6;
            lr.numCornerVertices = 2;
            var pts = new Vector3[6];
            for (int i = 0; i < 6; i++)
            {
                float rad = (30f + i * 60f) * Mathf.Deg2Rad;
                pts[i] = new Vector3(center.x + radius * Mathf.Cos(rad), y, center.y + radius * Mathf.Sin(rad));
            }
            lr.SetPositions(pts);
            lr.widthMultiplier = width;
            lr.startColor = color;
            lr.endColor = color;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return go;
        }

        private static Material TransparentUnlit(string name, Texture2D tex, Color color)
        {
            string path = $"{PlagueData}/{name}.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            m.mainTexture = tex;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material LitGlow(string name, Color color, float emission)
        {
            string path = $"{PlagueData}/{name}.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", 0.78f);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                m.SetColor("_EmissionColor", color * emission);
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Texture2D MakeRadialSoft(int n, float innerAlpha, float rimBoost)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f;
                    float v = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float edgeFade = Mathf.SmoothStep(1f, 0.72f, r);
                    float rim = Mathf.Exp(-Mathf.Pow((r - 0.86f) / 0.08f, 2f)) * rimBoost;
                    float a = Mathf.Clamp01(innerAlpha * edgeFade + rim * Mathf.SmoothStep(1f, 0.95f, r));
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply();
            return t;
        }

        private static Texture2D MakeSoftPuff(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f;
                    float v = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.1f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply();
            return t;
        }

        private static Texture2D MakeOceanWave(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float fx = x / (float)n * Mathf.PI * 2f;
                    float fy = y / (float)n * Mathf.PI * 2f;
                    float w1 = Mathf.Sin(fx * 3f + Mathf.Sin(fy * 2f) * 0.6f);
                    float w2 = Mathf.Sin(fy * 4f - fx * 2f) * 0.5f;
                    float w3 = Mathf.Cos((fx + fy) * 5f) * 0.25f;
                    float k = 0.5f + 0.5f * ((w1 + w2 + w3) / 1.75f);
                    float shade = Mathf.Lerp(0.84f, 1.08f, k);
                    t.SetPixel(x, y, new Color(shade, shade * 1.03f, shade * 1.05f, 1f));
                }
            t.Apply();
            return t;
        }

        private static Texture2D MakeDash(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float across = 1f - Mathf.Abs((y + 0.5f) / h * 2f - 1f);
                    float along = 0.45f + 0.55f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(x / (float)w * Mathf.PI * 2f), 3f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.SmoothStep(0f, 1f, across) * along)));
                }
            t.Apply();
            return t;
        }

        private static Texture2D SaveTexture(string file, Texture2D tex, TextureWrapMode wrap)
        {
            string path = $"{PlagueData}/{file}";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.alphaIsTransparency = true;
            imp.wrapMode = wrap;
            imp.mipmapEnabled = wrap == TextureWrapMode.Repeat;
            imp.sRGBTexture = true;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ============================================================================================
        // Scene Helpers
        // ============================================================================================

        private static Transform InstantiateBoard(Assets a, Transform parent, string name)
        {
            GameObject inst;
            if (a.SceneGlb != null)
            {
                inst = (GameObject)PrefabUtility.InstantiatePrefab(a.SceneGlb);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }
            else
            {
                inst = GameObject.CreatePrimitive(PrimitiveType.Plane);
                UnityEngine.Object.DestroyImmediate(inst.GetComponent<Collider>());
                inst.transform.localScale = new Vector3(32f, 1f, 32f);
            }
            inst.name = name;
            inst.transform.SetParent(parent, false);
            foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            return inst.transform;
        }

        private static void LiftSubmerged(Transform model)
        {
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                if (!(t.name.Contains("Crystal") || t.name.Contains("Bloom"))) continue;
                if (t.position.y < 0.35f) t.position = new Vector3(t.position.x, 0.7f, t.position.z);
            }
        }

        private static Light CreateSun()
        {
            var go = new GameObject("Sun_Directional");
            var sun = go.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.color = UmbraPalette.SunDay;
            sun.intensity = 1.35f;
            go.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            return sun;
        }

        private static Volume CreateVolume(string name, VolumeProfile profile, float weight, float priority)
        {
            var vol = new GameObject(name).AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;
            vol.weight = weight;
            vol.priority = priority;
            return vol;
        }

        private static T Child<T>(string name, Transform parent) where T : Component
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.AddComponent<T>();
        }

        private static T UIDoc<T>(string name, Transform parent, Assets a, float order) where T : MonoBehaviour
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = a.Panel;
            doc.sortingOrder = order;
            return go.AddComponent<T>();
        }

        private static Light MakeLight(string name, Transform parent, Vector3 local, Color color, float intensity, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        private static BeaconRing MakeBeacon(string name, Transform parent, Assets a, Color color, float radius, float width = 0.8f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.8f, 0f);
            var ring = go.AddComponent<BeaconRing>();
            Set(ring, "material", a.Plain);
            Set(ring, "color", color);
            Set(ring, "radius", radius);
            Set(ring, "width", width);
            Set(ring, "pulseScale", 2.1f);
            return ring;
        }

        private sealed class GroundProbe : IDisposable
        {
            private readonly List<MeshCollider> _temp = new List<MeshCollider>();

            public GroundProbe(Transform model)
            {
                foreach (MeshFilter mf in model.GetComponentsInChildren<MeshFilter>(false))
                {
                    if (mf.sharedMesh == null || mf.GetComponent<Collider>() != null) continue;
                    string n = mf.name;
                    if (n.Contains("Prop_") || n.Contains("Shuttle") || n.Contains("Glass") || n.Contains("Crystal") || n.Contains("Bloom") || n.Contains("Drone")) continue;
                    _temp.Add(mf.gameObject.AddComponent<MeshCollider>());
                }
                Physics.SyncTransforms();
            }

            public float HexGround(Vector2 center, float circumradius)
            {
                var hits = new List<float>();
                float sampleR = circumradius * 0.65f;
                for (int ring = 0; ring <= 2; ring++)
                {
                    int pts = ring == 0 ? 1 : ring * 6;
                    float rad = ring == 0 ? 0f : sampleR * (ring / 2f);
                    for (int k = 0; k < pts; k++)
                    {
                        float ang = k * Mathf.PI * 2f / pts;
                        float x = center.x + Mathf.Cos(ang) * rad;
                        float z = center.y + Mathf.Sin(ang) * rad;
                        if (Physics.Raycast(new Vector3(x, 200f, z), Vector3.down, out RaycastHit h, 400f, ~0, QueryTriggerInteraction.Ignore))
                            hits.Add(h.point.y);
                    }
                }
                if (hits.Count == 0) return 2f;
                hits.Sort();
                float g = hits[Mathf.Clamp(Mathf.RoundToInt(hits.Count * 0.60f), 0, hits.Count - 1)];
                return Mathf.Clamp(g, 0.8f, 15f);
            }

            public void Dispose()
            {
                foreach (MeshCollider c in _temp) if (c != null) UnityEngine.Object.DestroyImmediate(c);
                _temp.Clear();
            }
        }

        private static Transform MakeFallbackDrone(Transform parent, Vector3 pos)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(4.5f, 1.8f, 4.5f);
            go.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{DataRoot}/Materials/Mat_HostileRed.mat");
            return go.transform;
        }

        private static void MakePod(Transform parent, Vector3 pos, int index, Assets a)
        {
            var pod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pod.name = $"SupplyPod_{index + 1}";
            pod.transform.SetParent(parent, false);
            pod.transform.position = pos;
            pod.transform.localScale = new Vector3(4.6f, 1.4f, 4.6f);
            pod.layer = Layer("Prop");
            pod.GetComponent<Renderer>().sharedMaterial = a.PodHull;
            UnityEngine.Object.DestroyImmediate(pod.GetComponent<Collider>());
            var col = pod.AddComponent<SphereCollider>();
            col.radius = 0.55f;
            col.sharedMaterial = a.Bouncy;

            var band = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            band.name = "Band";
            UnityEngine.Object.DestroyImmediate(band.GetComponent<Collider>());
            band.transform.SetParent(pod.transform, false);
            band.transform.localScale = new Vector3(1.08f, 0.35f, 1.08f);
            band.GetComponent<Renderer>().sharedMaterial = a.PodBand;

            pod.AddComponent<Rigidbody>();
            pod.AddComponent<PhysicalSupplyPod>();
        }

        private static void MakeBoardWalls(Transform parent, Assets a)
        {
            float cx = (BoundsMin.x + BoundsMax.x) * 0.5f, cz = (BoundsMin.y + BoundsMax.y) * 0.5f;
            float w = BoundsMax.x - BoundsMin.x, d = BoundsMax.y - BoundsMin.y, t = 8f, margin = 6f;
            Wall("Wall_N", parent, new Vector3(cx, PlaneY, BoundsMax.y + margin + t * 0.5f), new Vector3(w + 40f, 36f, t), a);
            Wall("Wall_S", parent, new Vector3(cx, PlaneY, BoundsMin.y - margin - t * 0.5f), new Vector3(w + 40f, 36f, t), a);
            Wall("Wall_E", parent, new Vector3(BoundsMax.x + margin + t * 0.5f, PlaneY, cz), new Vector3(t, 36f, d + 40f), a);
            Wall("Wall_W", parent, new Vector3(BoundsMin.x - margin - t * 0.5f, PlaneY, cz), new Vector3(t, 36f, d + 40f), a);
        }

        private static void Wall(string name, Transform parent, Vector3 pos, Vector3 size, Assets a)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.layer = Layer("Boundary");
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
            bc.sharedMaterial = a.Bouncy;
        }

        private static SectorNode SectorAt(SectorNode[] sectors, Vector3 p)
        {
            foreach (SectorNode s in sectors) if (s != null && s.Contains(p)) return s;
            return null;
        }

        private static Transform NewAt(string name, Transform parent, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            return go.transform;
        }

        private static Transform Find(Transform root, string prefix)
        {
            if (root == null) return null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t != root && t.name.StartsWith(prefix, StringComparison.Ordinal)) return t;
            return null;
        }

        private static Transform FindExact(Transform root, string exact)
        {
            if (root == null) return null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == exact) return t;
            return null;
        }

        private static List<Transform> FindAll(Transform root, string prefix)
        {
            var list = new List<Transform>();
            if (root == null) return list;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t != root && t.name.StartsWith(prefix, StringComparison.Ordinal) &&
                    (t.parent == null || !t.parent.name.StartsWith(prefix, StringComparison.Ordinal)))
                    list.Add(t);
            return list;
        }

        private static List<Transform> FindAllContaining(Transform root, string token)
        {
            var list = new List<Transform>();
            if (root == null) return list;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root) continue;
                if (t.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0 &&
                    (t.parent == null || t.parent.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0))
                    list.Add(t);
            }
            return list;
        }

        private static void Hide(Transform root, string prefix)
        {
            Transform t = Find(root, prefix);
            if (t != null) t.gameObject.SetActive(false);
        }

        private static void HideAll(Transform root, string prefix)
        {
            foreach (Transform t in FindAll(root, prefix)) t.gameObject.SetActive(false);
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            if (layer < 0) return;
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        private static int Layer(string name)
        {
            int l = LayerMask.NameToLayer(name);
            return l < 0 ? 0 : l;
        }

        private static void EnsureLayerCollisions()
        {
            string[] names = { "Shuttle", "Enemy", "Prop", "Boundary" };
            for (int i = 0; i < names.Length; i++)
                for (int j = i; j < names.Length; j++)
                {
                    int x = LayerMask.NameToLayer(names[i]), y = LayerMask.NameToLayer(names[j]);
                    if (x < 0 || y < 0 || (names[i] == "Boundary" && names[j] == "Boundary")) continue;
                    Physics.IgnoreLayerCollision(x, y, false);
                }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static void Set(UnityEngine.Object target, string field, UnityEngine.Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            if (p == null) { Debug.LogWarning($"[UmbraReach] {target.GetType().Name}.{field} not found"); return; }
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Set(UnityEngine.Object target, string field, Color value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            if (p == null) { Debug.LogWarning($"[UmbraReach] {target.GetType().Name}.{field} not found"); return; }
            p.colorValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Set(UnityEngine.Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            if (p == null) { Debug.LogWarning($"[UmbraReach] {target.GetType().Name}.{field} not found"); return; }
            p.floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Set(UnityEngine.Object target, string field, SectorNode[] values)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
