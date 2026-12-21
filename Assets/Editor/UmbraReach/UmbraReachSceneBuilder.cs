using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UmbraReach.AI;
using UmbraReach.Audio;
using UmbraReach.Colony;
using UmbraReach.Core;
using UmbraReach.Data;
using UmbraReach.Interactables;
using UmbraReach.Player;
using UmbraReach.Quest;
using UmbraReach.Resources;
using UmbraReach.Shop;
using UmbraReach.UI;

namespace UmbraReach.Editor
{
    /// <summary>
    /// One-click Editor builder creating Tags, Layers, Collision Matrix, ScriptableObjects,
    /// URP Day/Eclipse VolumeProfiles, UI Toolkit PanelSettings/TSS, and all 3 scenes
    /// (MainMenu, ColonyOutpost_Level1, EndScreen) bound directly to Assets/Models/UmbraReach/scene1.glb.
    /// </summary>
    public static class UmbraReachSceneBuilder
    {
        private const string DataRoot = "Assets/_Project/Data";
        private const string ScenesRoot = "Assets/_Project/Scenes";
        private const string ModelsRoot = "Assets/Models/UmbraReach";
        private const string UiRoot = "Assets/UI";

        private static readonly string[] RequiredTags = { "Player", "Enemy", "Collectible", "Hazard", "Coolant" };
        private static readonly string[] RequiredLayers =
        {
            "Shuttle", "Enemy", "Prop", "Boundary", "Environment", "Trigger", "EnemyBlocker", "EnemySense"
        };

        // Headless batchmode entry point: -executeMethod UmbraReach.Editor.UmbraReachSceneBuilder.BuildAllScenesHeadless
        public static void BuildAllScenesHeadless()
        {
            try
            {
                BuildAllScenes();
                Debug.Log("[UmbraReach] Headless scene build completed with 0 errors.");
                EditorApplication.Exit(0);
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[UmbraReach] Headless scene build failed: {ex}");
                EditorApplication.Exit(1);
            }
        }

        // Retired legacy flying-sim builder (replaced by UmbraReachPlagueBuilder for the 7-hex Plague Inc. board).
        public static void BuildAllScenes()
        {
            EnsureFolders();
            SetupTagsLayersAndMatrix();

            string mainMenuPath = $"{ScenesRoot}/MainMenu.unity";
            string level1Path = $"{ScenesRoot}/ColonyOutpost_Level1.unity";
            string endScreenPath = $"{ScenesRoot}/EndScreen.unity";

            BuildMainMenuScene(mainMenuPath);
            BuildLevel1Scene(level1Path);
            BuildEndScreenScene(endScreenPath);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(mainMenuPath, true),
                new EditorBuildSettingsScene(level1Path, true),
                new EditorBuildSettingsScene(endScreenPath, true)
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorSceneManager.OpenScene(level1Path, OpenSceneMode.Single);
            Debug.Log("[UmbraReach] All 3 scenes built and registered in Build Settings! Open MainMenu or hit Play in ColonyOutpost_Level1.");
        }

        private class SharedAssets
        {
            public ShuttleStats ShuttleStats;
            public DifficultyProfile Cadet;
            public DifficultyProfile Colonist;
            public DifficultyProfile Commander;
            public List<UpgradeData> Upgrades;
            public LightingPreset DayLighting;
            public LightingPreset EclipseLighting;
            public VolumeProfile DayVolumeProfile;
            public VolumeProfile EclipseVolumeProfile;
            public PanelSettings PanelSettings;
            public StyleSheet MainStyleSheet;
            public Material FallbackHullMat;
            public Material FallbackCyanMat;
            public Material FallbackAmberMat;
            public Material FallbackRedMat;
            public Material FallbackYellowMat;
            public Material FallbackVioletMat;
            public Material FallbackBasaltMat;
            public Material FallbackWaterMat;
            public Material FallbackGreenMat;
        }

        private static void EnsureFolders()
        {
            string[] dirs =
            {
                "Assets/_Project",
                ScenesRoot,
                DataRoot,
                $"{DataRoot}/Upgrades",
                $"{DataRoot}/LightingPresets",
                $"{DataRoot}/Materials",
                UiRoot
            };
            foreach (string d in dirs)
            {
                if (!Directory.Exists(d))
                    Directory.CreateDirectory(d);
            }
            AssetDatabase.Refresh();
        }

        private static void SetupTagsLayersAndMatrix()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty tagsProp = tagManager.FindProperty("tags");
            foreach (string tag in RequiredTags)
            {
                if (tag == "Player") continue; // Built-in Unity tag
                bool exists = false;
                for (int i = 0; i < tagsProp.arraySize; i++)
                {
                    if (tagsProp.GetArrayElementAtIndex(i).stringValue == tag) { exists = true; break; }
                }
                if (!exists)
                {
                    int idx = tagsProp.arraySize;
                    tagsProp.InsertArrayElementAtIndex(idx);
                    tagsProp.GetArrayElementAtIndex(idx).stringValue = tag;
                }
            }

            SerializedProperty layersProp = tagManager.FindProperty("layers");
            foreach (string layer in RequiredLayers)
            {
                bool exists = false;
                for (int i = 8; i < layersProp.arraySize; i++)
                {
                    if (layersProp.GetArrayElementAtIndex(i).stringValue == layer) { exists = true; break; }
                }
                if (!exists)
                {
                    for (int i = 8; i < layersProp.arraySize; i++)
                    {
                        SerializedProperty sp = layersProp.GetArrayElementAtIndex(i);
                        if (string.IsNullOrEmpty(sp.stringValue))
                        {
                            sp.stringValue = layer;
                            break;
                        }
                    }
                }
            }
            tagManager.ApplyModifiedPropertiesWithoutUndo();

            // Layer Collision Matrix (GDD §3.2)
            int lShuttle = LayerMask.NameToLayer("Shuttle");
            int lEnemy = LayerMask.NameToLayer("Enemy");
            int lProp = LayerMask.NameToLayer("Prop");
            int lBoundary = LayerMask.NameToLayer("Boundary");
            int lEnv = LayerMask.NameToLayer("Environment");
            int lTrigger = LayerMask.NameToLayer("Trigger");
            int lEnemyBlocker = LayerMask.NameToLayer("EnemyBlocker");
            int lEnemySense = LayerMask.NameToLayer("EnemySense");

            if (lEnemy >= 0 && lTrigger >= 0) Physics.IgnoreLayerCollision(lEnemy, lTrigger, true);
            if (lShuttle >= 0 && lEnemyBlocker >= 0) Physics.IgnoreLayerCollision(lShuttle, lEnemyBlocker, true);
            if (lProp >= 0 && lEnemyBlocker >= 0) Physics.IgnoreLayerCollision(lProp, lEnemyBlocker, true);
            if (lEnemy >= 0 && lEnemyBlocker >= 0) Physics.IgnoreLayerCollision(lEnemy, lEnemyBlocker, false);

            if (lEnemySense >= 0)
            {
                for (int i = 0; i < 32; i++)
                    Physics.IgnoreLayerCollision(lEnemySense, i, i != lShuttle);
            }
            if (lShuttle >= 0 && lBoundary >= 0) Physics.IgnoreLayerCollision(lShuttle, lBoundary, false);
            if (lShuttle >= 0 && lEnv >= 0) Physics.IgnoreLayerCollision(lShuttle, lEnv, false);
        }

        private static SharedAssets CreateOrLoadSharedAssets()
        {
            var a = new SharedAssets();

            // 1. ShuttleStats
            a.ShuttleStats = LoadOrCreateSO<ShuttleStats>($"{DataRoot}/ShuttleStats.asset", s =>
            {
                s.flightHeight = 16f;
                s.baseSpeed = 8f;
                s.boostMultiplier = 1.6f;
                s.acceleration = 30f;
                s.minBounds = new Vector2(-60f, -80f);
                s.maxBounds = new Vector2(60f, 80f);
            });

            // 2. Difficulties
            a.Cadet = LoadOrCreateSO<DifficultyProfile>($"{DataRoot}/Difficulty_Cadet.asset", p =>
            {
                p.tier = DifficultyTier.Cadet;
                p.displayName = "Cadet";
                p.summary = "Lower O2 drain · Slower Bloom & drones · Starting Energy 75%.";
                p.startingO2 = 100f; p.startingEnergy = 75f; p.o2DrainMultiplier = 0.75f;
                p.bloomSpreadBaseRate = 0.30f; p.wardenPatrolSpeed = 4f; p.wardenChaseSpeed = 6f;
                p.swarmChaseSpeed = 5f; p.ventActiveDuration = 2f; p.ventOffDuration = 5f;
            });
            a.Colonist = LoadOrCreateSO<DifficultyProfile>($"{DataRoot}/Difficulty_Colonist.asset", p =>
            {
                p.tier = DifficultyTier.Colonist;
                p.displayName = "Colonist";
                p.summary = "Intended survival balance. Standard drain, Bloom spread, and drones.";
                p.startingO2 = 100f; p.startingEnergy = 60f; p.o2DrainMultiplier = 1.0f;
                p.bloomSpreadBaseRate = 0.40f; p.wardenPatrolSpeed = 5f; p.wardenChaseSpeed = 7.5f;
                p.swarmChaseSpeed = 6.5f; p.ventActiveDuration = 3f; p.ventOffDuration = 4f;
            });
            a.Commander = LoadOrCreateSO<DifficultyProfile>($"{DataRoot}/Difficulty_Commander.asset", p =>
            {
                p.tier = DifficultyTier.Commander;
                p.displayName = "Commander";
                p.summary = "High O2 drain · Faster Bloom · Drones outrun base shuttle speed.";
                p.startingO2 = 100f; p.startingEnergy = 45f; p.o2DrainMultiplier = 1.3f;
                p.bloomSpreadBaseRate = 0.55f; p.wardenPatrolSpeed = 6f; p.wardenChaseSpeed = 9f;
                p.swarmChaseSpeed = 8f; p.ventActiveDuration = 4f; p.ventOffDuration = 3f;
            });

            // 3. Upgrades
            a.Upgrades = new List<UpgradeData>
            {
                MakeUpgrade("ExpandedO2Reserve", UpgradeType.ExpandedO2Reserve, "Expanded O2 Reserve", 6, "Max O2 100 -> 125 (+25 O2 now)", "Longer intervals between scrubber trips."),
                MakeUpgrade("SolarFilm", UpgradeType.SolarFilm, "Solar Film", 5, "Day Solar Gain +30%", "Stronger daytime Energy economy."),
                MakeUpgrade("ReinforcedHull", UpgradeType.ReinforcedHull, "Reinforced Hull", 5, "Vent, Radiation & Hit Damage -30%", "Survive tight hazard corridors."),
                MakeUpgrade("IonThrusters", UpgradeType.IonThrusters, "Ion Thrusters", 4, "Base Speed +15%", "Faster routes & easier Stage 3 switch timing."),
                MakeUpgrade("CargoMagnet", UpgradeType.CargoMagnet, "Cargo Magnet", 3, "Pickup Radius 3.5m · Cargo Cap 10 -> 15", "Collect shards cleanly on the fly."),
                MakeUpgrade("BloomInhibitor", UpgradeType.BloomInhibitor, "Bloom Inhibitor", 6, "Pylons: -70% Bloom & 45s Freeze", "Stronger sector containment.")
            };

            // 4. Lighting Presets
            a.DayLighting = LoadOrCreateSO<LightingPreset>($"{DataRoot}/LightingPresets/LightingPreset_Day.asset", lp =>
            {
                lp.sunColor = UmbraPalette.SunDay;
                lp.sunIntensity = 1.35f;
                lp.sunEulerAngles = new Vector3(50f, -30f, 0f);
                lp.ambientSky = UmbraPalette.AmbientSkyDay;
                lp.ambientEquator = UmbraPalette.AmbientEquatorDay;
                lp.ambientGround = UmbraPalette.AmbientGroundDay;
                lp.fogColor = UmbraPalette.FogDay;
                lp.fogDensity = 0.0020f;
            });
            a.EclipseLighting = LoadOrCreateSO<LightingPreset>($"{DataRoot}/LightingPresets/LightingPreset_Eclipse.asset", lp =>
            {
                lp.sunColor = UmbraPalette.SunEclipse;
                lp.sunIntensity = 0.14f;
                lp.sunEulerAngles = new Vector3(15f, 35f, 0f);
                lp.ambientSky = UmbraPalette.AmbientSkyEclipse;
                lp.ambientEquator = UmbraPalette.AmbientEquatorEclipse;
                lp.ambientGround = UmbraPalette.AmbientGroundEclipse;
                lp.fogColor = UmbraPalette.FogEclipse;
                lp.fogDensity = 0.0068f;
            });

            // 5. URP Volume Profiles (every override parameter has overrideState = true)
            a.DayVolumeProfile = CreateOrUpdateVolumeProfile($"{DataRoot}/LightingPresets/VolumeProfile_Day.asset", false);
            a.EclipseVolumeProfile = CreateOrUpdateVolumeProfile($"{DataRoot}/LightingPresets/VolumeProfile_Eclipse.asset", true);

            // 6. UI Toolkit Theme & PanelSettings
            a.MainStyleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>($"{UiRoot}/UmbraReach.uss");
            string tssPath = $"{UiRoot}/UmbraReachTheme.tss";
            if (!File.Exists(tssPath))
            {
                File.WriteAllText(tssPath, "@import url(\"unity-theme://default\");\n@import url(\"UmbraReach.uss\");\n");
                AssetDatabase.ImportAsset(tssPath, ImportAssetOptions.ForceUpdate);
            }
            var tss = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(tssPath);
            a.PanelSettings = LoadOrCreateSO<PanelSettings>($"{UiRoot}/PanelSettings.asset", ps =>
            {
                ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                ps.referenceResolution = new Vector2Int(1920, 1080);
                ps.match = 0.5f;
                if (tss != null) ps.themeStyleSheet = tss;
            });
            if (tss != null && a.PanelSettings.themeStyleSheet == null)
            {
                a.PanelSettings.themeStyleSheet = tss;
                EditorUtility.SetDirty(a.PanelSettings);
            }

            // 7. Palette-driven URP materials (never Default-Material)
            a.FallbackHullMat = LoadOrCreateMat("Mat_HullWhite", UmbraPalette.HullWhiteDay, Color.black, 0f);
            a.FallbackCyanMat = LoadOrCreateMat("Mat_CyanGlow", UmbraPalette.CrystalDay, UmbraPalette.CrystalEclipse, 2.2f);
            a.FallbackAmberMat = LoadOrCreateMat("Mat_AmberGlow", UmbraPalette.ShuttleRingEclipse, UmbraPalette.ShuttleRingEclipse, 2.4f);
            a.FallbackRedMat = LoadOrCreateMat("Mat_HostileRed", UmbraPalette.HostileDay, UmbraPalette.HostileEclipse, 2.2f);
            a.FallbackYellowMat = LoadOrCreateMat("Mat_HazardYellow", UmbraPalette.HazardDay, UmbraPalette.HazardEclipse, 1.8f);
            a.FallbackVioletMat = LoadOrCreateMat("Mat_BloomViolet", UmbraPalette.BloomDay, UmbraPalette.BloomEclipse, 2.0f);
            a.FallbackBasaltMat = LoadOrCreateMat("Mat_Basalt", UmbraPalette.BasaltCliffDay, Color.black, 0f);
            a.FallbackWaterMat = LoadOrCreateMat("Mat_Water", UmbraPalette.WaterShallowDay, Color.black, 0f);
            a.FallbackGreenMat = LoadOrCreateMat("Mat_SafeGreen", UmbraPalette.SafeGreen, UmbraPalette.SafeGreen, 1.8f);

            // Persist all newly created ScriptableObjects/Materials to disk before calling NewScene()
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Re-load references from disk so NewScene(Single) never unloads unsaved instances
            a.ShuttleStats = AssetDatabase.LoadAssetAtPath<ShuttleStats>($"{DataRoot}/ShuttleStats.asset");
            a.Cadet = AssetDatabase.LoadAssetAtPath<DifficultyProfile>($"{DataRoot}/Difficulty_Cadet.asset");
            a.Colonist = AssetDatabase.LoadAssetAtPath<DifficultyProfile>($"{DataRoot}/Difficulty_Colonist.asset");
            a.Commander = AssetDatabase.LoadAssetAtPath<DifficultyProfile>($"{DataRoot}/Difficulty_Commander.asset");
            a.DayLighting = AssetDatabase.LoadAssetAtPath<LightingPreset>($"{DataRoot}/LightingPresets/LightingPreset_Day.asset");
            a.EclipseLighting = AssetDatabase.LoadAssetAtPath<LightingPreset>($"{DataRoot}/LightingPresets/LightingPreset_Eclipse.asset");
            a.DayVolumeProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>($"{DataRoot}/LightingPresets/VolumeProfile_Day.asset");
            a.EclipseVolumeProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>($"{DataRoot}/LightingPresets/VolumeProfile_Eclipse.asset");
            a.PanelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>($"{UiRoot}/PanelSettings.asset");
            a.MainStyleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>($"{UiRoot}/UmbraReach.uss");

            return a;
        }

        private static VolumeProfile CreateOrUpdateVolumeProfile(string path, bool isEclipse)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }

            if (!profile.TryGet(out Tonemapping tone)) tone = profile.Add<Tonemapping>(true);
            tone.mode.overrideState = true;
            tone.mode.value = TonemappingMode.ACES;

            if (!profile.TryGet(out Bloom bloom)) bloom = profile.Add<Bloom>(true);
            bloom.threshold.overrideState = true;
            bloom.threshold.value = isEclipse ? 0.9f : 1.1f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = isEclipse ? 0.85f : 0.30f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.68f;

            if (!profile.TryGet(out Vignette vig)) vig = profile.Add<Vignette>(true);
            vig.intensity.overrideState = true;
            vig.intensity.value = isEclipse ? 0.36f : 0.20f;
            vig.smoothness.overrideState = true;
            vig.smoothness.value = 0.40f;

            if (!profile.TryGet(out ColorAdjustments adj)) adj = profile.Add<ColorAdjustments>(true);
            adj.postExposure.overrideState = true;
            adj.postExposure.value = isEclipse ? -0.35f : 0.12f;
            adj.contrast.overrideState = true;
            adj.contrast.value = isEclipse ? 16f : 6f;
            adj.saturation.overrideState = true;
            adj.saturation.value = isEclipse ? -10f : 8f;

            if (!profile.TryGet(out WhiteBalance wb)) wb = profile.Add<WhiteBalance>(true);
            wb.temperature.overrideState = true;
            wb.temperature.value = isEclipse ? 18f : -8f;

            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static void BuildLevel1Scene(string scenePath)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SharedAssets a = CreateOrLoadSharedAssets();

            // --- CAMERA & LIGHTING ---
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<UniversalAdditionalCameraData>();
            var camRig = camGo.AddComponent<OrthographicCameraRig>();
            camRig.ConfigureCamera();

            var sunGo = new GameObject("Sun_Directional");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.color = UmbraPalette.SunDay;
            sun.intensity = 1.35f;
            sunGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var dayVol = CreateGlobalVolume("PostProcess_Day", a.DayVolumeProfile, 1f, 0f);
            var eclipseVol = CreateGlobalVolume("PostProcess_Eclipse", a.EclipseVolumeProfile, 0f, 1f);

            // --- CORE SYSTEMS ---
            var systemsRoot = new GameObject("--- SYSTEMS ---");
            var gameMgr = new GameObject("GameManager").AddComponent<GameManager>();
            gameMgr.transform.SetParent(systemsRoot.transform);
            SetField(gameMgr, "cadetProfile", a.Cadet);
            SetField(gameMgr, "colonistProfile", a.Colonist);
            SetField(gameMgr, "commanderProfile", a.Commander);

            var resMgr = new GameObject("ResourceManager").AddComponent<ResourceManager>();
            resMgr.transform.SetParent(systemsRoot.transform);

            var cycleMgr = new GameObject("CycleManager").AddComponent<CycleManager>();
            cycleMgr.transform.SetParent(systemsRoot.transform);
            cycleMgr.Configure(sun, dayVol, eclipseVol, a.DayLighting, a.EclipseLighting, 1f, false);

            var anomalyMgr = new GameObject("AnomalyManager").AddComponent<AnomalyManager>();
            anomalyMgr.transform.SetParent(systemsRoot.transform);

            var questMgr = new GameObject("QuestManager").AddComponent<QuestManager>();
            questMgr.transform.SetParent(systemsRoot.transform);

            var upgradeMgr = new GameObject("UpgradeManager").AddComponent<UpgradeManager>();
            upgradeMgr.transform.SetParent(systemsRoot.transform);
            upgradeMgr.SetCatalog(a.Upgrades);

            var swarmSpawner = new GameObject("SwarmSpawner").AddComponent<SwarmSpawner>();
            swarmSpawner.transform.SetParent(systemsRoot.transform);

            var audioGo = new GameObject("AudioManager");
            audioGo.transform.SetParent(systemsRoot.transform);
            audioGo.AddComponent<ProceduralAudioManager>();

            // --- ENVIRONMENT (scene1.glb if imported via glTFast, else procedural fallback) ---
            var envRoot = new GameObject("--- ENVIRONMENT ---");
            GameObject glbPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsRoot}/scene1.glb");
            GameObject sceneModelInstance = null;
            if (glbPrefab != null)
            {
                sceneModelInstance = (GameObject)PrefabUtility.InstantiatePrefab(glbPrefab);
                sceneModelInstance.name = "Scene1_GLB";
                sceneModelInstance.transform.SetParent(envRoot.transform, false);
                ValidateGlbMaterials(sceneModelInstance, a);
                Debug.Log("[UmbraReach] Bound imported Assets/Models/UmbraReach/scene1.glb into ColonyOutpost_Level1!");
            }
            else
            {
                Debug.LogWarning("[UmbraReach] scene1.glb is not yet imported as a Prefab (install glTFast via Tools > Umbra Reach > 1. Install glTFast Package, then re-run step 2). Creating playable fallback diorama.");
                sceneModelInstance = BuildFallbackDiorama(envRoot.transform, a);
            }

            // Locate key landmarks dynamically from scene1.glb (handles glTFast coordinate conversion automatically!)
            Transform spawnNode = FindChildByNamePrefix(sceneModelInstance.transform, "PlayerSpawn_HangarRing");
            Transform flightPlaneNode = FindChildByNamePrefix(sceneModelInstance.transform, "FlightPlane");
            Transform relayNode = FindChildByNamePrefix(sceneModelInstance.transform, "Prop_RelayConsole");
            Transform eastPadNode = FindChildByNamePrefix(sceneModelInstance.transform, "Prop_LandingPad");
            Transform spireGateNode = FindChildByExactOrPrefix(sceneModelInstance.transform, "Prop_BarrierGate");
            Transform dockGateNode = FindChildByExactOrPrefix(sceneModelInstance.transform, "Prop_BarrierGate.01");
            Transform staticShuttleNode = FindChildByNamePrefix(sceneModelInstance.transform, "Shuttle_Kestrel");

            if (flightPlaneNode != null) flightPlaneNode.gameObject.SetActive(false); // Helper plane invisible in play
            if (staticShuttleNode != null) staticShuttleNode.gameObject.SetActive(false); // Replaced by playable KESTREL

            float flightY = flightPlaneNode != null ? flightPlaneNode.position.y : 16f;
            a.ShuttleStats.flightHeight = flightY;
            EditorUtility.SetDirty(a.ShuttleStats);

            Vector3 spawnPos = spawnNode != null ? new Vector3(spawnNode.position.x, flightY, spawnNode.position.z) : new Vector3(5f, flightY, 8f);
            Vector3 relayPos = relayNode != null ? relayNode.position : new Vector3(-15f, 13.6f, -37.2f);
            Vector3 eastPadPos = eastPadNode != null ? eastPadNode.position : new Vector3(28f, 12f, -26f);
            Vector3 spireGatePos = spireGateNode != null ? spireGateNode.position : new Vector3(4f, 13.6f, -36.4f);
            Vector3 dockGatePos = dockGateNode != null ? dockGateNode.position : new Vector3(-33f, 0.8f, 24f);

            // Orient camera so Spire Core (relay/spireGate) is always at the TOP of the screen
            // (matches scene1_overview_day.png regardless of glTFast coordinate conversion)
            float cameraYaw = spireGatePos.z < spawnPos.z ? 180f : 0f;
            camRig.SetYaw(cameraYaw);
            Debug.Log($"[UmbraReach] Landmarks -> Spawn:{spawnPos} Relay:{relayPos} SpireGate:{spireGatePos} DockGate:{dockGatePos} EastPad:{eastPadPos} | CameraYaw:{cameraYaw}");

            // Detect X orientation sign from imported scene1.glb so fallback/derived coordinates always match
            float xSign = eastPadNode != null && eastPadNode.position.x < 0f ? -1f : 1f;

            // 4 Boundary Walls (120 x 160)
            CreateBoundaryWalls(envRoot.transform, flightY);

            // --- PLAYER: KESTREL SHUTTLE ---
            GameObject shuttleGo = BuildPlayableShuttle(spawnPos, a);
            camRig.SetTarget(shuttleGo.transform);

            // --- 6 COLONY SECTORS ---
            var sectors = BuildSixSectors(envRoot.transform, sceneModelInstance.transform, xSign, spawnPos, relayPos, eastPadPos, dockGatePos, a);
            anomalyMgr.SetSectors(sectors);

            // --- INTERACTABLES, QUEST CHAIN & HAZARDS ---
            var interactRoot = new GameObject("--- INTERACTABLES ---");

            // Wire existing GLB Energy Crystals (or spawn 16 fallback)
            WireOrCreateCrystals(sceneModelInstance.transform, interactRoot.transform, flightY, a);

            // Wire existing GLB Hazard Vents (or spawn 7 fallback)
            Vector3 ventRingCenter = WireOrCreateHazardVents(sceneModelInstance.transform, interactRoot.transform, xSign, a);

            // Wire Stage 2 Relay Console + Coolant Pressure Plate + Coolant Canister
            RelayConsole relayConsole = WireRelayAndCoolant(relayNode, relayPos, spireGatePos, flightY, interactRoot.transform, a);

            // Wire Stage 3 Stabilization Gate (Prop_BarrierGate) + West & East Array Switches
            StabilizationGate stabGate = WireStabilizationGate(spireGateNode, spireGatePos, flightY, interactRoot.transform, a);
            ArraySwitch westSwitch = CreateArraySwitch("ArraySwitch_West", "West Array", new Vector3(-34f * xSign, flightY - 2f, -32f), interactRoot.transform, a);
            ArraySwitch eastSwitch = CreateArraySwitch("ArraySwitch_East", "East Array", new Vector3(36f * xSign, flightY - 2f, -12f), interactRoot.transform, a);

            // Wire Dock Gate (Prop_BarrierGate.01, unlocked by Cyan Keycard)
            WireDockGate(dockGateNode, dockGatePos, flightY, interactRoot.transform, a);

            // Keycard on East Landing Pad
            CreatePickup("Keycard_Cyan", CollectibleType.CyanKeycard, new Vector3(eastPadPos.x, flightY, eastPadPos.z + 4f), interactRoot.transform, a.FallbackCyanMat);

            // 3 Stage-1 Power Cells (Garden Terraces, Canyon Floor Vent Ring, Hydro Docks behind Dock Gate)
            var cells = new List<PowerCell>
            {
                CreatePowerCell("PowerCell_A_Terraces", "Power Cell A (Terraces)", new Vector3(-38f * xSign, flightY, -24f), interactRoot.transform, a),
                CreatePowerCell("PowerCell_B_CanyonVents", "Power Cell B (Canyon Floor)", new Vector3(ventRingCenter.x, flightY, ventRingCenter.z), interactRoot.transform, a),
                CreatePowerCell("PowerCell_C_HydroDocks", "Power Cell C (Hydro Docks)", new Vector3(dockGatePos.x - 10f * xSign, flightY, dockGatePos.z + 18f), interactRoot.transform, a)
            };
            questMgr.Configure(cells, relayConsole, westSwitch, eastSwitch, stabGate);

            // 2 Docking Pads (Shop Terminals + Safe LightZones + EnemyBlocker)
            CreateDockingPad("DockingPad_A_HangarRing", "Hangar Ring Pad", spawnPos, sectors[0], interactRoot.transform, a);
            CreateDockingPad("DockingPad_B_EastPads", "East Landing Pad", new Vector3(eastPadPos.x, flightY, eastPadPos.z), sectors[5], interactRoot.transform, a);

            // 3 O2 Scrubbers (Sectors 1, 4, 5)
            CreateScrubber("Scrubber_1_Hangar", new Vector3(spawnPos.x - 8f * xSign, flightY - 1.5f, spawnPos.z + 4f), sectors[0], interactRoot.transform, a);
            CreateScrubber("Scrubber_2_HydroDocks", new Vector3(dockGatePos.x + 8f * xSign, flightY - 2f, dockGatePos.z + 14f), sectors[3], interactRoot.transform, a);
            CreateScrubber("Scrubber_3_CanyonFloor", new Vector3(ventRingCenter.x - 16f * xSign, flightY - 2f, ventRingCenter.z - 12f), sectors[4], interactRoot.transform, a);

            // 6 O2 Canisters (one-time +15 O2 pickups)
            Vector3[] o2Spots =
            {
                new Vector3(-22f * xSign, flightY, 16f),
                new Vector3(-44f * xSign, flightY, 38f),
                new Vector3(14f * xSign, flightY, 34f),
                new Vector3(44f * xSign, flightY, 12f),
                new Vector3(-28f * xSign, flightY, -54f),
                new Vector3(20f * xSign, flightY, -54f)
            };
            for (int i = 0; i < o2Spots.Length; i++)
                CreatePickup($"O2Canister_{i + 1}", CollectibleType.OxygenCanister, o2Spots[i], interactRoot.transform, a.FallbackGreenMat);

            // 4 Radiation Pools & 3 Rockfall Zones & 8 Drifting Debris Rigidbodies
            Vector3[] radSpots =
            {
                new Vector3(18f * xSign, flightY - 1.8f, 48f),
                new Vector3(42f * xSign, flightY - 1.8f, 54f),
                new Vector3(-16f * xSign, flightY - 1.8f, 52f),
                new Vector3(6f * xSign, flightY - 1.8f, 34f)
            };
            for (int i = 0; i < radSpots.Length; i++)
                CreateRadiationPool($"RadiationPool_{i + 1}", radSpots[i], interactRoot.transform, a);

            Vector3[] rockSpots =
            {
                new Vector3(16f * xSign, flightY, 26f),
                new Vector3(36f * xSign, flightY, 22f),
                new Vector3(26f * xSign, flightY, 62f)
            };
            for (int i = 0; i < rockSpots.Length; i++)
                CreateRockfallZone($"RockfallZone_{i + 1}", rockSpots[i], flightY, interactRoot.transform, a);

            CreateDriftingDebris(interactRoot.transform, flightY, xSign, a);

            // --- ENEMIES: 5 WARDEN DRONES (3 active at start, 2 reserve for escalation) ---
            var enemiesRoot = new GameObject("--- ENEMIES ---");
            WireOrCreateDrones(sceneModelInstance.transform, enemiesRoot.transform, flightY, xSign, a);

            // --- UI TOOLKIT DOCUMENTS ---
            var uiRoot = new GameObject("--- UI ---");
            CreateUIDoc<HUDController>("UI_HUD", uiRoot.transform, a, 0, c => c.SetStyleSheet(a.MainStyleSheet));
            CreateUIDoc<ColonyMapUI>("UI_ColonyMap", uiRoot.transform, a, 10, c => c.SetStyleSheet(a.MainStyleSheet));
            CreateUIDoc<ShopUIController>("UI_Shop", uiRoot.transform, a, 20, c => c.SetStyleSheet(a.MainStyleSheet));
            CreateUIDoc<PauseMenuController>("UI_Pause", uiRoot.transform, a, 30, c => c.SetStyleSheet(a.MainStyleSheet));
            CreateUIDoc<BriefingController>("UI_Briefing", uiRoot.transform, a, 40, c => c.SetStyleSheet(a.MainStyleSheet));

            EditorSceneManager.SaveScene(scene, scenePath);
        }

        private static void BuildMainMenuScene(string scenePath)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SharedAssets a = CreateOrLoadSharedAssets();

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 24f;
            camGo.AddComponent<AudioListener>();
            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            camGo.transform.position = new Vector3(0f, 52f, 26f);
            camGo.transform.rotation = Quaternion.Euler(42f, 180f, 0f);

            var sunGo = new GameObject("Sun_Directional");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;

            var dayVol = CreateGlobalVolume("PostProcess_Day", a.DayVolumeProfile, 1f, 0f);
            var eclipseVol = CreateGlobalVolume("PostProcess_Eclipse", a.EclipseVolumeProfile, 0f, 1f);

            var backdrop = new GameObject("MenuBackdrop");
            GameObject glb = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsRoot}/scene1.glb");
            if (glb != null)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(glb);
                inst.transform.SetParent(backdrop.transform, false);
            }
            else
            {
                BuildFallbackDiorama(backdrop.transform, a);
            }

            var cycle = new GameObject("CycleManager").AddComponent<CycleManager>();
            cycle.Configure(sun, dayVol, eclipseVol, a.DayLighting, a.EclipseLighting, 4f, true);

            new GameObject("AudioManager").AddComponent<ProceduralAudioManager>();

            CreateUIDoc<MainMenuController>("UI_MainMenu", null, a, 0, c => c.SetStyleSheet(a.MainStyleSheet));

            EditorSceneManager.SaveScene(scene, scenePath);
        }

        private static void BuildEndScreenScene(string scenePath)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SharedAssets a = CreateOrLoadSharedAssets();

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 24f;
            camGo.AddComponent<AudioListener>();
            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            camGo.transform.position = new Vector3(0f, 52f, 26f);
            camGo.transform.rotation = Quaternion.Euler(42f, 180f, 0f);

            var sunGo = new GameObject("Sun_Directional");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;

            var dayVol = CreateGlobalVolume("PostProcess_Day", a.DayVolumeProfile, 1f, 0f);
            var eclipseVol = CreateGlobalVolume("PostProcess_Eclipse", a.EclipseVolumeProfile, 0f, 1f);

            var backdrop = new GameObject("EndBackdrop");
            GameObject glb = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsRoot}/scene1.glb");
            if (glb != null)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(glb);
                inst.transform.SetParent(backdrop.transform, false);
            }
            else
            {
                BuildFallbackDiorama(backdrop.transform, a);
            }

            var cycle = new GameObject("CycleManager").AddComponent<CycleManager>();
            cycle.Configure(sun, dayVol, eclipseVol, a.DayLighting, a.EclipseLighting, 0f, true);

            CreateUIDoc<EndScreenController>("UI_EndScreen", null, a, 0, c =>
            {
                c.SetStyleSheet(a.MainStyleSheet);
                SetField(c, "backdropCycle", cycle);
            });

            EditorSceneManager.SaveScene(scene, scenePath);
        }

        // --- SCENE CONSTRUCTION HELPERS ---

        private static GameObject BuildPlayableShuttle(Vector3 spawnPos, SharedAssets a)
        {
            var root = new GameObject("Kestrel");
            root.tag = "Player";
            int shuttleLayer = LayerMask.NameToLayer("Shuttle");
            if (shuttleLayer >= 0) root.layer = shuttleLayer;
            root.transform.position = spawnPos;

            var cap = root.AddComponent<CapsuleCollider>();
            cap.direction = 2; // Z-aligned horizontal capsule
            cap.radius = 0.85f;
            cap.height = 2.4f;

            var rb = root.AddComponent<Rigidbody>();
            rb.useGravity = false;
            var clamp = root.AddComponent<BoundaryClamp>();
            var ctrl = root.AddComponent<ShuttleController>();

            var visualParent = new GameObject("Visual");
            visualParent.transform.SetParent(root.transform, false);
            var visuals = visualParent.AddComponent<ShuttleVisuals>();

            GameObject shuttleGlb = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsRoot}/props/Shuttle_Kestrel.glb");
            if (shuttleGlb != null)
            {
                var meshInst = (GameObject)PrefabUtility.InstantiatePrefab(shuttleGlb);
                meshInst.transform.SetParent(visualParent.transform, false);
                meshInst.transform.localPosition = Vector3.zero;
                RemoveCollidersRecursive(meshInst);
            }
            else
            {
                BuildFallbackShuttleMesh(visualParent.transform, a);
            }

            TrailRenderer leftTrail = CreateWingTrail(visualParent.transform, "Trail_Left", new Vector3(-0.95f, 0f, -1.0f), a.FallbackCyanMat);
            TrailRenderer rightTrail = CreateWingTrail(visualParent.transform, "Trail_Right", new Vector3(0.95f, 0f, -1.0f), a.FallbackCyanMat);

            var spotGo = new GameObject("EclipseSpotlight");
            spotGo.transform.SetParent(visualParent.transform, false);
            spotGo.transform.localPosition = new Vector3(0f, 0.3f, 1.1f);
            spotGo.transform.localRotation = Quaternion.Euler(22f, 0f, 0f);
            var spot = spotGo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.spotAngle = 42f;
            spot.range = 34f;
            spot.color = UmbraPalette.ShuttleRingEclipse;
            spot.intensity = 0f;
            spot.enabled = false;

            visuals.Configure(visualParent.transform, spot, leftTrail, rightTrail, a.ShuttleStats);
            ctrl.Configure(a.ShuttleStats, visuals);
            clamp.Configure(a.ShuttleStats);
            return root;
        }

        private static List<Sector> BuildSixSectors(
            Transform parent,
            Transform sceneModel,
            float xSign,
            Vector3 spawnPos,
            Vector3 relayPos,
            Vector3 eastPadPos,
            Vector3 dockGatePos,
            SharedAssets a)
        {
            var container = new GameObject("ColonySectors");
            container.transform.SetParent(parent, false);

            var specs = new (int idx, string name, Vector2 center, Vector2 size, float startBloom)[]
            {
                (1, "Hangar Ring", new Vector2(spawnPos.x, spawnPos.z), new Vector2(40f, 44f), 0f),
                (2, "Garden Terraces", new Vector2(-40f * xSign, -28f), new Vector2(44f, 64f), 0f),
                (3, "Spire Core", new Vector2(relayPos.x * 0.5f, relayPos.z - 8f), new Vector2(44f, 48f), 0f),
                (4, "Hydro Docks", new Vector2(dockGatePos.x - 4f * xSign, dockGatePos.z + 20f), new Vector2(46f, 56f), 20f),
                (5, "Canyon Floor", new Vector2(28f * xSign, 44f), new Vector2(54f, 58f), 0f),
                (6, "East Landing Pads", new Vector2(eastPadPos.x + 6f * xSign, eastPadPos.z), new Vector2(44f, 64f), 0f)
            };

            var sectors = new List<Sector>();
            foreach (var sp in specs)
            {
                var sGo = new GameObject($"Sector_{sp.idx}_{sp.name.Replace(" ", "")}");
                sGo.transform.SetParent(container.transform, false);
                sGo.transform.position = new Vector3(sp.center.x, 16f, sp.center.y);

                var sec = sGo.AddComponent<Sector>();
                sec.sectorIndex = sp.idx;
                sec.sectorName = sp.name;
                sec.worldCenterXZ = sp.center;
                sec.worldSizeXZ = sp.size;
                sec.startingBloom = sp.startBloom;
                sectors.Add(sec);

                // Place one Stabilizer Pylon per sector
                CreateStabilizerPylon($"Pylon_S{sp.idx}_{sp.name.Replace(" ", "")}",
                    new Vector3(sp.center.x, 14.5f, sp.center.y), sec, sGo.transform, a);
            }

            // GDD §3.9 neighbor graph:
            // S1: 2,3,4,5 | S2: 1,3 | S3: 1,2,6 | S4: 1,5 | S5: 1,4,6 | S6: 3,5
            LinkNeighbors(sectors, 0, 1, 2, 3, 4);
            LinkNeighbors(sectors, 1, 0, 2);
            LinkNeighbors(sectors, 2, 0, 1, 5);
            LinkNeighbors(sectors, 3, 0, 4);
            LinkNeighbors(sectors, 4, 0, 3, 5);
            LinkNeighbors(sectors, 5, 2, 4);

            // Attach imported Prop_UmbralBloom_* meshes to their nearest sector so they grow with Bloom %
            var blooms = FindAllChildrenByPrefix(sceneModel, "Prop_UmbralBloom");
            foreach (Transform b in blooms)
            {
                Sector nearest = FindNearestSector(sectors, b.position);
                if (nearest != null) nearest.bloomVisuals.Add(b);
            }

            return sectors;
        }

        private static void WireOrCreateCrystals(Transform sceneModel, Transform parent, float flightY, SharedAssets a)
        {
            var glbCrystals = FindAllChildrenByPrefix(sceneModel, "Prop_EnergyCrystal");
            if (glbCrystals.Count > 0)
            {
                foreach (Transform c in glbCrystals)
                {
                    var col = c.gameObject.AddComponent<Collectible>();
                    col.Configure(CollectibleType.EnergyCrystal, c, 45f);
                    c.gameObject.tag = "Collectible";
                }
                return;
            }

            Vector3[] fallbackPositions =
            {
                new Vector3(-40f, flightY, -34f), new Vector3(-50f, flightY, -12f), new Vector3(-35f, flightY, -62f),
                new Vector3(-26f, flightY, -4f), new Vector3(-44f, flightY, 22f), new Vector3(-34f, flightY, 50f),
                new Vector3(18f, flightY, -58f), new Vector3(38f, flightY, -44f), new Vector3(50f, flightY, -28f),
                new Vector3(24f, flightY, -2f), new Vector3(40f, flightY, 30f), new Vector3(22f, flightY, 56f),
                new Vector3(48f, flightY, 60f), new Vector3(12f, flightY, 20f), new Vector3(-20f, flightY, -20f),
                new Vector3(-52f, flightY, -70f)
            };
            for (int i = 0; i < fallbackPositions.Length; i++)
                CreatePickup($"EnergyCrystal_{i + 1}", CollectibleType.EnergyCrystal, fallbackPositions[i], parent, a.FallbackCyanMat);
        }

        private static Vector3 WireOrCreateHazardVents(Transform sceneModel, Transform parent, float xSign, SharedAssets a)
        {
            var vents = new List<Transform>();
            var plumes = new List<Transform>();
            foreach (Transform t in sceneModel.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("Prop_HazardVent_Plume")) plumes.Add(t);
                else if (t.name.StartsWith("Prop_HazardVent")) vents.Add(t);
            }

            if (vents.Count > 0)
            {
                Vector3 centroid = Vector3.zero;
                for (int i = 0; i < vents.Count; i++)
                {
                    Transform v = vents[i];
                    centroid += v.position;
                    v.gameObject.tag = "Hazard";

                    // Match existing plume or create one reaching up to Y=16
                    GameObject plumeGo = null;
                    foreach (Transform p in plumes)
                    {
                        if (Vector3.Distance(p.position, v.position) < 2.0f) { plumeGo = p.gameObject; break; }
                    }
                    if (plumeGo == null)
                    {
                        plumeGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        plumeGo.name = "VentPlume";
                        plumeGo.transform.SetParent(v, false);
                        plumeGo.transform.localPosition = new Vector3(0f, 8f, 0f);
                        plumeGo.transform.localScale = new Vector3(1.8f, 8f, 1.8f);
                        Object.DestroyImmediate(plumeGo.GetComponent<Collider>());
                        plumeGo.GetComponent<Renderer>().sharedMaterial = a.FallbackYellowMat;
                    }

                    var lightGo = new GameObject("VentLight");
                    lightGo.transform.SetParent(v, false);
                    lightGo.transform.localPosition = new Vector3(0f, 12f, 0f);
                    var pt = lightGo.AddComponent<Light>();
                    pt.type = LightType.Point;
                    pt.range = 10f;
                    pt.color = UmbraPalette.HazardEclipse;

                    var hv = v.gameObject.AddComponent<HazardVent>();
                    hv.Configure((i % 3) * 2.2f, plumeGo, v.GetComponentInChildren<Renderer>(), pt);
                }
                return centroid / vents.Count;
            }

            // Fallback vent ring on Canyon Floor
            Vector3 center = new Vector3(29f * xSign, 1.5f, 44f);
            for (int i = 0; i < 6; i++)
            {
                float ang = i * Mathf.PI * 2f / 6f;
                Vector3 pos = center + new Vector3(Mathf.Cos(ang) * 8.5f, 0f, Mathf.Sin(ang) * 8.5f);
                var vGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                vGo.name = $"HazardVent_{i + 1}";
                vGo.tag = "Hazard";
                vGo.transform.SetParent(parent, false);
                vGo.transform.position = pos;
                vGo.transform.localScale = new Vector3(3f, 0.5f, 3f);
                Object.DestroyImmediate(vGo.GetComponent<Collider>());
                vGo.GetComponent<Renderer>().sharedMaterial = a.FallbackYellowMat;

                var plume = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                plume.name = "Plume";
                plume.transform.SetParent(vGo.transform, false);
                plume.transform.localPosition = new Vector3(0f, 16f, 0f);
                plume.transform.localScale = new Vector3(0.75f, 16f, 0.75f);
                Object.DestroyImmediate(plume.GetComponent<Collider>());
                plume.GetComponent<Renderer>().sharedMaterial = a.FallbackYellowMat;

                var lightGo = new GameObject("VentLight");
                lightGo.transform.SetParent(vGo.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 15f, 0f);
                var pt = lightGo.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.range = 10f;

                var hv = vGo.AddComponent<HazardVent>();
                hv.Configure((i % 3) * 2.2f, plume, vGo.GetComponent<Renderer>(), pt);
            }
            return center;
        }

        private static RelayConsole WireRelayAndCoolant(
            Transform relayNode,
            Vector3 relayPos,
            Vector3 spireGatePos,
            float flightY,
            Transform parent,
            SharedAssets a)
        {
            GameObject relayGo;
            if (relayNode != null)
            {
                relayGo = relayNode.gameObject;
            }
            else
            {
                relayGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                relayGo.name = "RelayConsole";
                relayGo.transform.SetParent(parent, false);
                relayGo.transform.position = relayPos;
                relayGo.transform.localScale = new Vector3(2.8f, 2.5f, 1.8f);
                relayGo.GetComponent<Renderer>().sharedMaterial = a.FallbackHullMat;
            }

            var rLightGo = new GameObject("RelayStatusLight");
            rLightGo.transform.SetParent(relayGo.transform, false);
            rLightGo.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            var rLight = rLightGo.AddComponent<Light>();
            rLight.type = LightType.Point;
            rLight.range = 14f;

            var lineGo = new GameObject("RelayPowerLine");
            lineGo.transform.SetParent(parent, false);
            var lr = lineGo.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.startWidth = 0.45f;
            lr.endWidth = 0.45f;
            lr.SetPosition(0, new Vector3(relayPos.x, flightY - 0.5f, relayPos.z));
            lr.SetPosition(1, new Vector3(spireGatePos.x, flightY - 0.5f, spireGatePos.z));
            lr.sharedMaterial = a.FallbackCyanMat;
            lr.enabled = false;

            // Coolant Pressure Plate right beside Relay Console
            Vector3 platePos = new Vector3(relayPos.x + 5.5f, flightY - 0.5f, relayPos.z + 3.5f);
            var plateGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plateGo.name = "CoolantPressurePlate";
            plateGo.transform.SetParent(parent, false);
            plateGo.transform.position = platePos;
            plateGo.transform.localScale = new Vector3(3.6f, 0.35f, 3.6f);
            var plateCol = plateGo.GetComponent<BoxCollider>();
            plateCol.isTrigger = true;
            plateCol.size = new Vector3(1.1f, 12f, 1.1f);
            plateGo.GetComponent<Renderer>().sharedMaterial = a.FallbackCyanMat;
            int triggerLayer = LayerMask.NameToLayer("Trigger");
            if (triggerLayer >= 0) plateGo.layer = triggerLayer;

            var plateLightGo = new GameObject("PlateLight");
            plateLightGo.transform.SetParent(plateGo.transform, false);
            plateLightGo.transform.localPosition = new Vector3(0f, 2f, 0f);
            var plateLight = plateLightGo.AddComponent<Light>();
            plateLight.type = LightType.Point;
            plateLight.range = 9f;

            var plate = plateGo.AddComponent<PressurePlate>();
            plate.Configure(true, plateGo.transform, plateLight, plateGo.GetComponent<Renderer>());

            // Physics-Reactive Coolant Canister (shuttle pushes it onto the plate)
            Vector3 canPos = new Vector3(relayPos.x + 11f, flightY, relayPos.z + 9f);
            var canGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            canGo.name = "CoolantCanister";
            canGo.tag = "Coolant";
            int propLayer = LayerMask.NameToLayer("Prop");
            if (propLayer >= 0) canGo.layer = propLayer;
            canGo.transform.SetParent(parent, false);
            canGo.transform.position = canPos;
            canGo.transform.localScale = new Vector3(1.6f, 1.2f, 1.6f);
            canGo.GetComponent<Renderer>().sharedMaterial = a.FallbackCyanMat;
            canGo.AddComponent<Rigidbody>();
            canGo.AddComponent<CoolantCanister>();

            var console = relayGo.AddComponent<RelayConsole>();
            console.Configure(plate, rLight, lr);
            return console;
        }

        private static StabilizationGate WireStabilizationGate(
            Transform gateNode,
            Vector3 gatePos,
            float flightY,
            Transform parent,
            SharedAssets a)
        {
            GameObject gateGo = gateNode != null ? gateNode.gameObject : new GameObject("StabilizationGate");
            if (gateNode == null)
            {
                gateGo.transform.SetParent(parent, false);
                gateGo.transform.position = gatePos;
            }

            GameObject fieldVisual = FindChildByNamePrefix(gateGo.transform, "Prop_BarrierGate_Field")?.gameObject;
            if (fieldVisual == null)
            {
                fieldVisual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                fieldVisual.name = "StabilizationField";
                fieldVisual.transform.SetParent(gateGo.transform, false);
                fieldVisual.transform.localPosition = new Vector3(0f, 3f, 0f);
                fieldVisual.transform.localScale = new Vector3(9f, 6f, 1.2f);
                Object.DestroyImmediate(fieldVisual.GetComponent<Collider>());
                fieldVisual.GetComponent<Renderer>().sharedMaterial = a.FallbackCyanMat;
            }

            var blockerGo = new GameObject("GateBlocker");
            blockerGo.transform.SetParent(gateGo.transform, false);
            blockerGo.transform.position = new Vector3(gatePos.x, flightY, gatePos.z);
            int envLayer = LayerMask.NameToLayer("Environment");
            if (envLayer >= 0) blockerGo.layer = envLayer;
            var blockerCol = blockerGo.AddComponent<BoxCollider>();
            blockerCol.size = new Vector3(9f, 8f, 1.8f);

            var lightGo = new GameObject("GateStatusLight");
            lightGo.transform.SetParent(gateGo.transform, false);
            lightGo.transform.position = new Vector3(gatePos.x, flightY + 3f, gatePos.z);
            var statusLight = lightGo.AddComponent<Light>();
            statusLight.type = LightType.Point;
            statusLight.range = 18f;

            var gate = gateGo.AddComponent<Gate>();
            gate.Configure("Stabilization Gate", false, blockerCol, fieldVisual, null, statusLight);

            var stab = gateGo.AddComponent<StabilizationGate>();
            stab.Configure(gate, gateGo.transform, statusLight);
            return stab;
        }

        private static void WireDockGate(Transform dockGateNode, Vector3 dockGatePos, float flightY, Transform parent, SharedAssets a)
        {
            GameObject gateGo = dockGateNode != null ? dockGateNode.gameObject : new GameObject("DockGate_Keycard");
            if (dockGateNode == null)
            {
                gateGo.transform.SetParent(parent, false);
                gateGo.transform.position = dockGatePos;
            }

            GameObject fieldVisual = FindChildByNamePrefix(gateGo.transform, "Prop_BarrierGate_Field")?.gameObject;
            if (fieldVisual == null)
            {
                fieldVisual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                fieldVisual.name = "DockGateField";
                fieldVisual.transform.SetParent(gateGo.transform, false);
                fieldVisual.transform.position = new Vector3(dockGatePos.x, flightY, dockGatePos.z);
                fieldVisual.transform.localScale = new Vector3(7f, 6f, 1.2f);
                Object.DestroyImmediate(fieldVisual.GetComponent<Collider>());
                fieldVisual.GetComponent<Renderer>().sharedMaterial = a.FallbackRedMat;
            }

            var blockerGo = new GameObject("DockGateBlocker");
            blockerGo.transform.SetParent(gateGo.transform, false);
            blockerGo.transform.position = new Vector3(dockGatePos.x, flightY, dockGatePos.z);
            int envLayer = LayerMask.NameToLayer("Environment");
            if (envLayer >= 0) blockerGo.layer = envLayer;
            var col = blockerGo.AddComponent<BoxCollider>();
            col.size = new Vector3(7.5f, 8f, 1.8f);

            var lightGo = new GameObject("DockGateLight");
            lightGo.transform.SetParent(gateGo.transform, false);
            lightGo.transform.position = new Vector3(dockGatePos.x, flightY + 2f, dockGatePos.z);
            var lt = lightGo.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.range = 12f;

            var gate = gateGo.AddComponent<Gate>();
            gate.Configure("Hydro Dock Gate", true, col, fieldVisual, null, lt);
        }

        private static void WireOrCreateDrones(Transform sceneModel, Transform parent, float flightY, float xSign, SharedAssets a)
        {
            var glbDrones = FindAllChildrenByPrefix(sceneModel, "Prop_WardenDrone");
            var droneRootList = new List<GameObject>();

            if (glbDrones.Count > 0)
            {
                foreach (Transform d in glbDrones)
                    droneRootList.Add(d.gameObject);
            }

            // Ensure 5 total drones (3 active at start, 2 reserve for Stage 2 & 3 escalation)
            Vector3[] extraPositions =
            {
                new Vector3(-30f * xSign, flightY, -18f),
                new Vector3(34f * xSign, flightY, -6f),
                new Vector3(22f * xSign, flightY, 40f),
                new Vector3(-10f * xSign, flightY, 46f),
                new Vector3(0f, flightY, -22f)
            };

            GameObject dronePrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsRoot}/props/Prop_WardenDrone.glb");
            int nextIdx = 0;
            while (droneRootList.Count < 5 && nextIdx < extraPositions.Length)
            {
                GameObject go;
                if (dronePrefab != null)
                {
                    go = (GameObject)PrefabUtility.InstantiatePrefab(dronePrefab);
                    go.name = $"WardenDrone_{droneRootList.Count + 1}";
                    go.transform.SetParent(parent, false);
                    go.transform.position = extraPositions[nextIdx];
                }
                else
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.name = $"WardenDrone_{droneRootList.Count + 1}";
                    go.transform.SetParent(parent, false);
                    go.transform.position = extraPositions[nextIdx];
                    go.transform.localScale = new Vector3(1.6f, 0.7f, 1.8f);
                    go.GetComponent<Renderer>().sharedMaterial = a.FallbackRedMat;
                }
                droneRootList.Add(go);
                nextIdx++;
            }

            int enemyLayer = LayerMask.NameToLayer("Enemy");
            for (int i = 0; i < droneRootList.Count; i++)
            {
                GameObject dGo = droneRootList[i];
                dGo.tag = "Enemy";
                if (enemyLayer >= 0) dGo.layer = enemyLayer;
                Vector3 basePos = new Vector3(dGo.transform.position.x, flightY, dGo.transform.position.z);
                dGo.transform.position = basePos;

                RemoveCollidersRecursive(dGo);
                var sphere = dGo.AddComponent<SphereCollider>();
                sphere.radius = 0.85f;

                var eyeLightGo = new GameObject("EyeLight");
                eyeLightGo.transform.SetParent(dGo.transform, false);
                eyeLightGo.transform.localPosition = new Vector3(0f, 0.5f, 0.7f);
                var eyeLight = eyeLightGo.AddComponent<Light>();
                eyeLight.type = LightType.Point;
                eyeLight.range = 8f;

                var rb = dGo.AddComponent<Rigidbody>();
                rb.useGravity = false;
                var drone = dGo.AddComponent<WardenDrone>();
                var droneRend = dGo.GetComponentInChildren<Renderer>();
                if (droneRend != null && droneRend.gameObject != dGo)
                {
                    var anim = droneRend.gameObject.AddComponent<SimpleAnimator>();
                    anim.Configure(false, Vector3.zero, true, 0.14f, 0.9f, false);
                }

                var waypoints = new List<Vector3>
                {
                    basePos + new Vector3(-9f, 0f, -7f),
                    basePos + new Vector3(9f, 0f, -7f),
                    basePos + new Vector3(9f, 0f, 7f),
                    basePos + new Vector3(-9f, 0f, 7f)
                };
                drone.Configure(waypoints, eyeLight, dGo.GetComponentInChildren<Renderer>(), flightY);

                // First 3 active at start; #4 and #5 activate on Stage 2 and Stage 3 escalation (GDD §3.6)
                dGo.SetActive(i < 3);
            }
        }

        private static PowerCell CreatePowerCell(string name, string label, Vector3 pos, Transform parent, SharedAssets a)
        {
            var go = new GameObject(name);
            go.tag = "Collectible";
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            body.name = "CellCore";
            body.transform.SetParent(go.transform, false);
            body.transform.localScale = new Vector3(1.0f, 1.1f, 1.0f);
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.GetComponent<Renderer>().sharedMaterial = a.FallbackCyanMat;

            // Tall cyan vertical beacon shaft readable from 60-deg orthographic camera
            var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beam.name = "LightBeam";
            beam.transform.SetParent(go.transform, false);
            beam.transform.localPosition = new Vector3(0f, 4f, 0f);
            beam.transform.localScale = new Vector3(0.28f, 5.5f, 0.28f);
            Object.DestroyImmediate(beam.GetComponent<Collider>());
            beam.GetComponent<Renderer>().sharedMaterial = a.FallbackCyanMat;
            var beamAnim = beam.AddComponent<SimpleAnimator>();
            beamAnim.Configure(false, Vector3.zero, false, 0f, 0f, true);

            var ptGo = new GameObject("CellGlow");
            ptGo.transform.SetParent(go.transform, false);
            var pt = ptGo.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = UmbraPalette.CrystalEclipse;
            pt.range = 12f;
            pt.intensity = 7f;

            var cell = go.AddComponent<PowerCell>();
            cell.Configure(label, body.transform);
            return cell;
        }

        private static ArraySwitch CreateArraySwitch(string name, string id, Vector3 pos, Transform parent, SharedAssets a)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            var pylon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pylon.name = "SwitchMast";
            pylon.transform.SetParent(go.transform, false);
            pylon.transform.localScale = new Vector3(1.1f, 2.5f, 1.1f);
            Object.DestroyImmediate(pylon.GetComponent<Collider>());
            pylon.GetComponent<Renderer>().sharedMaterial = a.FallbackAmberMat;

            var ltGo = new GameObject("SwitchLight");
            ltGo.transform.SetParent(go.transform, false);
            ltGo.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            var lt = ltGo.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.range = 14f;

            var sw = go.AddComponent<ArraySwitch>();
            sw.Configure(id, lt, 25f);
            return sw;
        }

        private static void CreateStabilizerPylon(string name, Vector3 pos, Sector sector, Transform parent, SharedAssets a)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            var mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            mast.name = "PylonMast";
            mast.transform.SetParent(go.transform, false);
            mast.transform.localScale = new Vector3(0.75f, 2.4f, 0.75f);
            Object.DestroyImmediate(mast.GetComponent<Collider>());
            mast.GetComponent<Renderer>().sharedMaterial = a.FallbackHullMat;

            var dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "ContainmentDome";
            dome.transform.SetParent(go.transform, false);
            dome.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            dome.transform.localScale = new Vector3(14f, 0.35f, 14f);
            Object.DestroyImmediate(dome.GetComponent<Collider>());
            var domeRend = dome.GetComponent<Renderer>();
            domeRend.sharedMaterial = a.FallbackCyanMat;
            domeRend.enabled = false;

            var ltGo = new GameObject("PylonLight");
            ltGo.transform.SetParent(go.transform, false);
            ltGo.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            var lt = ltGo.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.range = 14f;

            var pylon = go.AddComponent<StabilizerPylon>();
            pylon.Configure(sector, lt, domeRend);
        }

        private static void CreateDockingPad(string name, string padLabel, Vector3 pos, Sector sector, Transform parent, SharedAssets a)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "PadSafeHalo";
            ring.transform.SetParent(go.transform, false);
            ring.transform.localPosition = new Vector3(0f, -1.6f, 0f);
            ring.transform.localScale = new Vector3(8.5f, 0.15f, 8.5f);
            Object.DestroyImmediate(ring.GetComponent<Collider>());
            ring.GetComponent<Renderer>().sharedMaterial = a.FallbackAmberMat;

            // EnemyBlocker ring collider so Warden Drones cannot enter Docking Pad safe zones (GDD §3.6)
            var blocker = new GameObject("EnemyBlockerZone");
            blocker.transform.SetParent(go.transform, false);
            int blockerLayer = LayerMask.NameToLayer("EnemyBlocker");
            if (blockerLayer >= 0) blocker.layer = blockerLayer;
            var sphere = blocker.AddComponent<SphereCollider>();
            sphere.radius = 6.5f;

            var ltGo = new GameObject("PadFloodlight");
            ltGo.transform.SetParent(go.transform, false);
            ltGo.transform.localPosition = new Vector3(0f, 4f, 0f);
            var lt = ltGo.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.color = UmbraPalette.WindowGlowEclipse;
            lt.range = 18f;
            lt.intensity = 9f;

            var shop = go.AddComponent<ShopTerminal>();
            shop.Configure(padLabel, sector, lt);
        }

        private static void CreateScrubber(string name, Vector3 pos, Sector sector, Transform parent, SharedAssets a)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            var tower = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tower.name = "ScrubberBody";
            tower.transform.SetParent(go.transform, false);
            tower.transform.localScale = new Vector3(1.8f, 1.5f, 1.8f);
            Object.DestroyImmediate(tower.GetComponent<Collider>());
            tower.GetComponent<Renderer>().sharedMaterial = a.FallbackHullMat;

            var rotor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rotor.name = "Turbine";
            rotor.transform.SetParent(go.transform, false);
            rotor.transform.localPosition = new Vector3(0f, 1.8f, 0f);
            rotor.transform.localScale = new Vector3(2.2f, 0.2f, 0.45f);
            Object.DestroyImmediate(rotor.GetComponent<Collider>());
            rotor.GetComponent<Renderer>().sharedMaterial = a.FallbackGreenMat;

            var scrubber = go.AddComponent<ScrubberStation>();
            scrubber.Configure(sector, rotor.transform);
        }

        private static void CreatePickup(string name, CollectibleType type, Vector3 pos, Transform parent, Material mat)
        {
            var go = GameObject.CreatePrimitive(type == CollectibleType.CyanKeycard ? PrimitiveType.Cube : PrimitiveType.Capsule);
            go.name = name;
            go.tag = "Collectible";
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = type == CollectibleType.CyanKeycard
                ? new Vector3(1.1f, 0.25f, 0.7f)
                : new Vector3(0.85f, 0.85f, 0.85f);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = mat;
            var col = go.AddComponent<Collectible>();
            col.Configure(type, go.transform, 45f);
        }

        private static void CreateRadiationPool(string name, Vector3 pos, Transform parent, SharedAssets a)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.tag = "Hazard";
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(6.4f, 0.12f, 6.4f);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = a.FallbackYellowMat;
            go.AddComponent<RadiationPool>();
        }

        private static void CreateRockfallZone(string name, Vector3 pos, float flightY, Transform parent, SharedAssets a)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;

            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "WarningShadow";
            disc.transform.SetParent(go.transform, false);
            disc.transform.localPosition = new Vector3(0f, -0.8f, 0f);
            disc.transform.localScale = Vector3.zero;
            Object.DestroyImmediate(disc.GetComponent<Collider>());
            disc.GetComponent<Renderer>().sharedMaterial = a.FallbackRedMat;

            var rf = go.AddComponent<RockfallZone>();
            rf.Configure(disc.transform, a.FallbackBasaltMat, flightY);
        }

        private static void CreateDriftingDebris(Transform parent, float flightY, float xSign, SharedAssets a)
        {
            int propLayer = LayerMask.NameToLayer("Prop");
            Vector3[] positions =
            {
                new Vector3(-12f * xSign, flightY, -6f),
                new Vector3(14f * xSign, flightY, 12f),
                new Vector3(-24f * xSign, flightY, 32f),
                new Vector3(18f * xSign, flightY, 30f),
                new Vector3(-8f * xSign, flightY, -24f),
                new Vector3(24f * xSign, flightY, -14f),
                new Vector3(30f * xSign, flightY, 56f),
                new Vector3(-18f * xSign, flightY, 52f)
            };

            for (int i = 0; i < positions.Length; i++)
            {
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.name = $"DriftingDebris_{i + 1}";
                if (propLayer >= 0) box.layer = propLayer;
                box.transform.SetParent(parent, false);
                box.transform.position = positions[i];
                box.transform.localScale = new Vector3(1.4f, 0.8f, 1.1f);
                box.GetComponent<Renderer>().sharedMaterial = a.FallbackHullMat;

                var rb = box.AddComponent<Rigidbody>();
                rb.mass = 0.5f;
                rb.useGravity = false;
                rb.linearDamping = 0.8f;
                rb.angularDamping = 0.8f;
                rb.constraints = RigidbodyConstraints.FreezePositionY;
            }
        }

        private static void CreateBoundaryWalls(Transform parent, float flightY)
        {
            var wallsRoot = new GameObject("BoundaryWalls");
            wallsRoot.transform.SetParent(parent, false);
            int boundaryLayer = LayerMask.NameToLayer("Boundary");

            CreateWall("Wall_North", new Vector3(0f, flightY, 81f), new Vector3(124f, 20f, 2f), wallsRoot.transform, boundaryLayer);
            CreateWall("Wall_South", new Vector3(0f, flightY, -81f), new Vector3(124f, 20f, 2f), wallsRoot.transform, boundaryLayer);
            CreateWall("Wall_East", new Vector3(61f, flightY, 0f), new Vector3(2f, 20f, 164f), wallsRoot.transform, boundaryLayer);
            CreateWall("Wall_West", new Vector3(-61f, flightY, 0f), new Vector3(2f, 20f, 164f), wallsRoot.transform, boundaryLayer);
        }

        private static void CreateWall(string name, Vector3 pos, Vector3 size, Transform parent, int layer)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            if (layer >= 0) go.layer = layer;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
        }

        private static GameObject BuildFallbackDiorama(Transform parent, SharedAssets a)
        {
            var root = new GameObject("FallbackColonyDiorama");
            root.transform.SetParent(parent, false);

            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "Water";
            water.transform.SetParent(root.transform, false);
            water.transform.position = new Vector3(0f, 0f, 0f);
            water.transform.localScale = new Vector3(16f, 1f, 20f);
            Object.DestroyImmediate(water.GetComponent<Collider>());
            water.GetComponent<Renderer>().sharedMaterial = a.FallbackWaterMat;

            var spire = GameObject.CreatePrimitive(PrimitiveType.Cube);
            spire.name = "Colony_SpireCore";
            spire.transform.SetParent(root.transform, false);
            spire.transform.position = new Vector3(0f, 12f, -48f);
            spire.transform.localScale = new Vector3(44f, 22f, 26f);
            Object.DestroyImmediate(spire.GetComponent<Collider>());
            spire.GetComponent<Renderer>().sharedMaterial = a.FallbackHullMat;

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Colony_HangarRing";
            ring.transform.SetParent(root.transform, false);
            ring.transform.position = new Vector3(5f, 10f, 8f);
            ring.transform.localScale = new Vector3(24f, 2f, 24f);
            Object.DestroyImmediate(ring.GetComponent<Collider>());
            ring.GetComponent<Renderer>().sharedMaterial = a.FallbackHullMat;

            var westCliff = GameObject.CreatePrimitive(PrimitiveType.Cube);
            westCliff.name = "Terrain_WestTerraces";
            westCliff.transform.SetParent(root.transform, false);
            westCliff.transform.position = new Vector3(-44f, 6f, -18f);
            westCliff.transform.localScale = new Vector3(32f, 12f, 84f);
            Object.DestroyImmediate(westCliff.GetComponent<Collider>());
            westCliff.GetComponent<Renderer>().sharedMaterial = a.FallbackBasaltMat;

            var eastCliff = GameObject.CreatePrimitive(PrimitiveType.Cube);
            eastCliff.name = "Terrain_EastPlateau";
            eastCliff.transform.SetParent(root.transform, false);
            eastCliff.transform.position = new Vector3(42f, 6f, -16f);
            eastCliff.transform.localScale = new Vector3(34f, 12f, 76f);
            Object.DestroyImmediate(eastCliff.GetComponent<Collider>());
            eastCliff.GetComponent<Renderer>().sharedMaterial = a.FallbackBasaltMat;

            return root;
        }

        private static void BuildFallbackShuttleMesh(Transform parent, SharedAssets a)
        {
            var hull = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hull.name = "Fuselage";
            hull.transform.SetParent(parent, false);
            hull.transform.localScale = new Vector3(0.9f, 0.45f, 2.3f);
            Object.DestroyImmediate(hull.GetComponent<Collider>());
            hull.GetComponent<Renderer>().sharedMaterial = a.FallbackHullMat;

            var wings = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wings.name = "SweptWings";
            wings.transform.SetParent(parent, false);
            wings.transform.localPosition = new Vector3(0f, 0f, -0.25f);
            wings.transform.localScale = new Vector3(2.2f, 0.14f, 0.9f);
            Object.DestroyImmediate(wings.GetComponent<Collider>());
            wings.GetComponent<Renderer>().sharedMaterial = a.FallbackHullMat;

            var canopy = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            canopy.name = "Canopy";
            canopy.transform.SetParent(parent, false);
            canopy.transform.localPosition = new Vector3(0f, 0.22f, 0.45f);
            canopy.transform.localScale = new Vector3(0.55f, 0.35f, 0.9f);
            Object.DestroyImmediate(canopy.GetComponent<Collider>());
            canopy.GetComponent<Renderer>().sharedMaterial = a.FallbackCyanMat;

            var ringL = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ringL.name = "ThrusterRing_L";
            ringL.transform.SetParent(parent, false);
            ringL.transform.localPosition = new Vector3(-0.95f, 0f, -0.8f);
            ringL.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ringL.transform.localScale = new Vector3(0.45f, 0.25f, 0.45f);
            Object.DestroyImmediate(ringL.GetComponent<Collider>());
            ringL.GetComponent<Renderer>().sharedMaterial = a.FallbackAmberMat;

            var ringR = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ringR.name = "ThrusterRing_R";
            ringR.transform.SetParent(parent, false);
            ringR.transform.localPosition = new Vector3(0.95f, 0f, -0.8f);
            ringR.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ringR.transform.localScale = new Vector3(0.45f, 0.25f, 0.45f);
            Object.DestroyImmediate(ringR.GetComponent<Collider>());
            ringR.GetComponent<Renderer>().sharedMaterial = a.FallbackAmberMat;
        }

        private static TrailRenderer CreateWingTrail(Transform parent, string name, Vector3 localPos, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var tr = go.AddComponent<TrailRenderer>();
            tr.time = 0.55f;
            tr.startWidth = 0.22f;
            tr.endWidth = 0.02f;
            tr.sharedMaterial = mat;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            return tr;
        }

        private static Volume CreateGlobalVolume(string name, VolumeProfile profile, float weight, float priority)
        {
            var go = new GameObject(name);
            var vol = go.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = profile;
            vol.weight = weight;
            vol.priority = priority;
            return vol;
        }

        private static T CreateUIDoc<T>(string name, Transform parent, SharedAssets a, float sortOrder, System.Action<T> init)
            where T : MonoBehaviour
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = a.PanelSettings;
            doc.sortingOrder = sortOrder;
            var comp = go.AddComponent<T>();
            init?.Invoke(comp);
            return comp;
        }

        private static UpgradeData MakeUpgrade(string fileName, UpgradeType type, string displayName, int cost, string effect, string note)
        {
            return LoadOrCreateSO<UpgradeData>($"{DataRoot}/Upgrades/{fileName}.asset", u =>
            {
                u.type = type;
                u.displayName = displayName;
                u.shardCost = cost;
                u.effectSummary = effect;
                u.tacticalNote = note;
            });
        }

        private static T LoadOrCreateSO<T>(string path, System.Action<T> init) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                init?.Invoke(asset);
                AssetDatabase.CreateAsset(asset, path);
            }
            else
            {
                init?.Invoke(asset);
                EditorUtility.SetDirty(asset);
            }
            return asset;
        }

        private static Material LoadOrCreateMat(string name, Color baseColor, Color emissionColor, float emissionIntensity)
        {
            string path = $"{DataRoot}/Materials/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            else if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);

            if (emissionIntensity > 0f && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emissionColor * emissionIntensity);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void LinkNeighbors(List<Sector> sectors, int idx, params int[] others)
        {
            sectors[idx].neighbors.Clear();
            foreach (int o in others)
                sectors[idx].neighbors.Add(sectors[o]);
        }

        private static Sector FindNearestSector(List<Sector> sectors, Vector3 pos)
        {
            Sector best = null;
            float bestD = float.MaxValue;
            foreach (var s in sectors)
            {
                float dx = pos.x - s.worldCenterXZ.x;
                float dz = pos.z - s.worldCenterXZ.y;
                float d = dx * dx + dz * dz;
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        private static Transform FindChildByNamePrefix(Transform root, string prefix)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith(prefix)) return t;
            }
            return null;
        }

        private static Transform FindChildByExactOrPrefix(Transform root, string exactName)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == exactName) return t;
            }
            return null;
        }

        private static List<Transform> FindAllChildrenByPrefix(Transform root, string prefix)
        {
            var list = new List<Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith(prefix)) list.Add(t);
            }
            return list;
        }

        private static void RemoveCollidersRecursive(GameObject go)
        {
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(c);
        }

        private static void ValidateGlbMaterials(GameObject root, SharedAssets a)
        {
            int totalRenderers = 0;
            int remapped = 0;
            var shadersSeen = new HashSet<string>();

            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                totalRenderers++;
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    bool broken = m == null || m.shader == null || m.shader.name.Contains("Error") || m.shader.name == "Standard";
                    if (m != null && m.shader != null) shadersSeen.Add(m.shader.name);
                    if (!broken) continue;

                    string matName = m != null ? m.name : r.name;
                    mats[i] = PickFallbackMaterial(matName, a);
                    changed = true;
                    remapped++;
                }
                if (changed) r.sharedMaterials = mats;
            }
            Debug.Log($"[UmbraReach] GLB Material Check: {totalRenderers} renderers, {remapped} remapped, shaders: {string.Join(", ", shadersSeen)}");
        }

        private static Material PickFallbackMaterial(string name, SharedAssets a)
        {
            if (name.Contains("Crystal") || name.Contains("Glass") || name.Contains("Barrier")) return a.FallbackCyanMat;
            if (name.Contains("Drone") || name.Contains("Lock")) return a.FallbackRedMat;
            if (name.Contains("Hazard") || name.Contains("Plume")) return a.FallbackYellowMat;
            if (name.Contains("Bloom")) return a.FallbackVioletMat;
            if (name.Contains("Water") || name.Contains("Shallows")) return a.FallbackWaterMat;
            if (name.Contains("Basalt") || name.Contains("Rock")) return a.FallbackBasaltMat;
            if (name.Contains("Thruster") || name.Contains("PadLight")) return a.FallbackAmberMat;
            return a.FallbackHullMat;
        }

        private static void SetField(Object target, string fieldName, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
