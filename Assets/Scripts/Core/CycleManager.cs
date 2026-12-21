using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UmbraReach.Data;

namespace UmbraReach.Core
{
    public enum CyclePhase
    {
        Day,
        Dusk,
        Eclipse,
        Dawn
    }

    /// <summary>
    /// Drives the TRAPPIST-1e Day / Dusk / Eclipse / Dawn cycle (GDD §2.4 & §3.7).
    /// Blends directional light, gradient ambient, fog, dual URP Global Volumes,
    /// and scene1.glb material emissives to smoothly transition to the scene1_eclipse.glb look.
    /// </summary>
    public class CycleManager : MonoBehaviour
    {
        [Header("Phase Durations (seconds)")]
        [SerializeField] private float dayDuration = 90f;
        [SerializeField] private float duskDuration = 15f;
        [SerializeField] private float eclipseDuration = 60f;
        [SerializeField] private float dawnDuration = 15f;
        [SerializeField] private float lateEclipseDuration = 75f;
        [SerializeField] private int deepenOnCycleNumber = 5;

        [Header("Mode")]
        [Tooltip("Multiplier for Main Menu preview (4x in GDD §5.3).")]
        [SerializeField] private float cycleSpeedMultiplier = 1f;
        [SerializeField] private bool visualOnlyMode;

        [Header("Scene References")]
        [SerializeField] private Light directionalSun;
        [SerializeField] private Volume dayVolume;
        [SerializeField] private Volume eclipseVolume;
        [SerializeField] private LightingPreset dayPreset;
        [SerializeField] private LightingPreset eclipsePreset;

        public CyclePhase CurrentPhase { get; private set; } = CyclePhase.Day;
        public float EclipseWeight { get; private set; }
        public float SolarFactor => 1f - EclipseWeight;
        public int CycleCount { get; private set; } = 1;
        public float CycleTime { get; private set; }
        public float TimeToNextPhase { get; private set; }
        public float NormalizedCycleProgress { get; private set; }
        public bool IsEclipse => CurrentPhase == CyclePhase.Eclipse;

        public event Action<CyclePhase> OnPhaseChanged;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int GltfBaseColorId = Shader.PropertyToID("baseColorFactor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int GltfEmissiveId = Shader.PropertyToID("emissiveFactor");

        private readonly List<Material> _windowMaterials = new List<Material>();
        private readonly List<Material> _thrusterMaterials = new List<Material>();
        private readonly List<Material> _padLightMaterials = new List<Material>();
        private readonly List<Material> _waterMaterials = new List<Material>();
        private readonly List<Material> _waterDeepMaterials = new List<Material>();
        private readonly List<Material> _bloomMaterials = new List<Material>();
        private bool _materialsCollected;

        public void Configure(
            Light sun,
            Volume dayVol,
            Volume eclipseVol,
            LightingPreset day,
            LightingPreset eclipse,
            float speedScale = 1f,
            bool visualOnly = false)
        {
            directionalSun = sun;
            dayVolume = dayVol;
            eclipseVolume = eclipseVol;
            dayPreset = day;
            eclipsePreset = eclipse;
            cycleSpeedMultiplier = speedScale;
            visualOnlyMode = visualOnly;
        }

        public void ApplyDifficulty(DifficultyProfile profile)
        {
            if (profile == null) return;
            eclipseDuration = profile.eclipseDuration;
            lateEclipseDuration = profile.lateEclipseDuration;
        }

        private void Start()
        {
            EnsureDefaultPresets();
            if (directionalSun == null)
            {
                Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
                foreach (var l in lights)
                {
                    if (l.type == LightType.Directional) { directionalSun = l; break; }
                }
            }

            CollectSceneMaterials();
            ApplyLighting(0f);
        }

        public void CollectSceneMaterials()
        {
            _windowMaterials.Clear();
            _thrusterMaterials.Clear();
            _padLightMaterials.Clear();
            _waterMaterials.Clear();
            _waterDeepMaterials.Clear();
            _bloomMaterials.Clear();

            var seen = new HashSet<Material>();
            Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            foreach (Renderer r in renderers)
            {
                if (r == null) continue;
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    if (m == null) continue;
                    string n = m.name;
                    bool tracked =
                        n.Contains("M_Glass") ||
                        n.Contains("M_Thruster") ||
                        n.Contains("M_Canopy") ||
                        n.Contains("M_PadLight") ||
                        n.Contains("M_Water") ||
                        n.Contains("M_Shallows") ||
                        n.Contains("M_Bloom");
                    if (!tracked) continue;

                    // Use runtime instance materials so we never mutate imported assets on disk.
                    Material[] instMats = r.materials;
                    Material inst = instMats[i];
                    if (inst == null || !seen.Add(inst)) continue;

                    if (n.Contains("M_Glass")) _windowMaterials.Add(inst);
                    else if (n.Contains("M_Thruster") || n.Contains("M_Canopy")) _thrusterMaterials.Add(inst);
                    else if (n.Contains("M_PadLight")) _padLightMaterials.Add(inst);
                    else if (n.Contains("M_WaterDeep")) _waterDeepMaterials.Add(inst);
                    else if (n.Contains("M_Water") || n.Contains("M_Shallows")) _waterMaterials.Add(inst);
                    else if (n.Contains("M_Bloom")) _bloomMaterials.Add(inst);
                }
            }
            _materialsCollected = true;
        }

        private void Update()
        {
            if (!visualOnlyMode && GameManager.Instance != null && GameManager.Instance.State != GameState.Playing)
                return;

            float activeEclipseDur = CycleCount >= deepenOnCycleNumber ? lateEclipseDuration : eclipseDuration;
            float totalCycle = dayDuration + duskDuration + activeEclipseDur + dawnDuration;

            CycleTime += Time.deltaTime * cycleSpeedMultiplier;
            if (CycleTime >= totalCycle)
            {
                CycleTime -= totalCycle;
                CycleCount++;
                if (!visualOnlyMode && CycleCount == deepenOnCycleNumber)
                {
                    GameManager.Instance?.PostLanternMessage(
                        "The Long Conjunction is deepening. Eclipses will now last longer.");
                }
            }

            NormalizedCycleProgress = Mathf.Clamp01(CycleTime / totalCycle);

            CyclePhase nextPhase;
            float targetEclipse;
            float tEndDay = dayDuration;
            float tEndDusk = tEndDay + duskDuration;
            float tEndEclipse = tEndDusk + activeEclipseDur;

            if (CycleTime < tEndDay)
            {
                nextPhase = CyclePhase.Day;
                targetEclipse = 0f;
                TimeToNextPhase = tEndDay - CycleTime;
            }
            else if (CycleTime < tEndDusk)
            {
                nextPhase = CyclePhase.Dusk;
                float u = (CycleTime - tEndDay) / duskDuration;
                targetEclipse = Mathf.SmoothStep(0f, 1f, u);
                TimeToNextPhase = tEndDusk - CycleTime;
            }
            else if (CycleTime < tEndEclipse)
            {
                nextPhase = CyclePhase.Eclipse;
                targetEclipse = 1f;
                TimeToNextPhase = tEndEclipse - CycleTime;
            }
            else
            {
                nextPhase = CyclePhase.Dawn;
                float u = (CycleTime - tEndEclipse) / dawnDuration;
                targetEclipse = Mathf.SmoothStep(1f, 0f, u);
                TimeToNextPhase = totalCycle - CycleTime;
            }

            if (nextPhase != CurrentPhase)
            {
                CurrentPhase = nextPhase;
                OnPhaseChanged?.Invoke(CurrentPhase);
                if (!visualOnlyMode && GameManager.Instance != null)
                {
                    if (CurrentPhase == CyclePhase.Dusk)
                        GameManager.Instance.PostLanternMessage("Conjunction in 15 seconds. Eclipse incoming — solar offline soon.");
                    else if (CurrentPhase == CyclePhase.Eclipse)
                        GameManager.Instance.PostLanternMessage("Total Eclipse active. Umbral Bloom accelerating and swarms detected!");
                    else if (CurrentPhase == CyclePhase.Dawn)
                        GameManager.Instance.PostLanternMessage("Terminator light returning. Swarms dissipating — solar restoring.");
                }
            }

            EclipseWeight = targetEclipse;
            ApplyLighting(EclipseWeight);
        }

        public void ForceEclipseNow()
        {
            CycleTime = dayDuration + duskDuration + 0.1f;
            EclipseWeight = 1f;
            if (CurrentPhase != CyclePhase.Eclipse)
            {
                CurrentPhase = CyclePhase.Eclipse;
                OnPhaseChanged?.Invoke(CurrentPhase);
            }
            ApplyLighting(1f);
        }

        public void ForceStaticWeight(float weight)
        {
            EnsureDefaultPresets();
            if (!_materialsCollected) CollectSceneMaterials();
            EclipseWeight = Mathf.Clamp01(weight);
            ApplyLighting(EclipseWeight);
        }

        public void ApplyLighting(float t)
        {
            if (dayPreset == null || eclipsePreset == null) EnsureDefaultPresets();

            if (directionalSun != null)
            {
                directionalSun.color = Color.Lerp(dayPreset.sunColor, eclipsePreset.sunColor, t);
                directionalSun.intensity = Mathf.Lerp(dayPreset.sunIntensity, eclipsePreset.sunIntensity, t);
                Quaternion dayRot = Quaternion.Euler(dayPreset.sunEulerAngles);
                Quaternion ecRot = Quaternion.Euler(eclipsePreset.sunEulerAngles);
                directionalSun.transform.rotation = Quaternion.Slerp(dayRot, ecRot, t);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(dayPreset.ambientSky, eclipsePreset.ambientSky, t);
            RenderSettings.ambientEquatorColor = Color.Lerp(dayPreset.ambientEquator, eclipsePreset.ambientEquator, t);
            RenderSettings.ambientGroundColor = Color.Lerp(dayPreset.ambientGround, eclipsePreset.ambientGround, t);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Color.Lerp(dayPreset.fogColor, eclipsePreset.fogColor, t);
            RenderSettings.fogDensity = Mathf.Lerp(dayPreset.fogDensity, eclipsePreset.fogDensity, t);

            if (dayVolume != null) dayVolume.weight = 1f - t;
            if (eclipseVolume != null) eclipseVolume.weight = t;

            UpdateSceneMaterials(t);
        }

        private void UpdateSceneMaterials(float t)
        {
            Color winEm = Color.Lerp(
                UmbraPalette.GlassAccentDay * 0.15f,
                UmbraPalette.WindowGlowEclipse * 2.1f,
                t);

            for (int i = 0; i < _windowMaterials.Count; i++)
            {
                SetEmission(_windowMaterials[i], winEm);
            }

            Color thrusterEm = Color.Lerp(
                UmbraPalette.ShuttleRingDay * 0.6f,
                UmbraPalette.ShuttleRingEclipse * 2.6f,
                t);

            for (int i = 0; i < _thrusterMaterials.Count; i++)
            {
                SetEmission(_thrusterMaterials[i], thrusterEm);
            }

            Color padEm = Color.Lerp(
                UmbraPalette.WindowGlowEclipse * 0.5f,
                UmbraPalette.ShuttleRingEclipse * 2.5f,
                t);
            for (int i = 0; i < _padLightMaterials.Count; i++)
            {
                SetEmission(_padLightMaterials[i], padEm);
            }

            Color waterShallow = Color.Lerp(UmbraPalette.WaterShallowDay, UmbraPalette.WaterShallowEclipse, t);
            for (int i = 0; i < _waterMaterials.Count; i++)
            {
                SetBaseColor(_waterMaterials[i], waterShallow);
            }

            Color waterDeep = Color.Lerp(UmbraPalette.WaterDeepDay, UmbraPalette.WaterDeepEclipse, t);
            for (int i = 0; i < _waterDeepMaterials.Count; i++)
            {
                SetBaseColor(_waterDeepMaterials[i], waterDeep);
            }

            Color bloomEm = Color.Lerp(UmbraPalette.BloomDay * 0.8f, UmbraPalette.BloomEclipse * 2.2f, t);
            for (int i = 0; i < _bloomMaterials.Count; i++)
            {
                SetEmission(_bloomMaterials[i], bloomEm);
            }
        }

        private static void SetBaseColor(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty(GltfBaseColorId))
            {
                Color prev = m.GetColor(GltfBaseColorId);
                c.a = prev.a;
                m.SetColor(GltfBaseColorId, c);
            }
            if (m.HasProperty(BaseColorId))
            {
                Color prev = m.GetColor(BaseColorId);
                c.a = prev.a;
                m.SetColor(BaseColorId, c);
            }
            else if (m.HasProperty(ColorId))
            {
                Color prev = m.GetColor(ColorId);
                c.a = prev.a;
                m.SetColor(ColorId, c);
            }
        }

        private static void SetEmission(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty(GltfEmissiveId))
            {
                m.SetColor(GltfEmissiveId, c);
            }
            if (m.HasProperty(EmissionColorId))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor(EmissionColorId, c);
            }
        }

        private void EnsureDefaultPresets()
        {
            if (dayPreset == null)
            {
                dayPreset = ScriptableObject.CreateInstance<LightingPreset>();
                dayPreset.sunColor = UmbraPalette.SunDay;
                dayPreset.sunIntensity = 1.3f;
                dayPreset.sunEulerAngles = new Vector3(50f, -30f, 0f);
                dayPreset.ambientSky = UmbraPalette.AmbientSkyDay;
                dayPreset.ambientEquator = UmbraPalette.AmbientEquatorDay;
                dayPreset.ambientGround = UmbraPalette.AmbientGroundDay;
                dayPreset.fogColor = UmbraPalette.FogDay;
                dayPreset.fogDensity = 0.0022f;
            }

            if (eclipsePreset == null)
            {
                eclipsePreset = ScriptableObject.CreateInstance<LightingPreset>();
                eclipsePreset.sunColor = UmbraPalette.SunEclipse;
                eclipsePreset.sunIntensity = 0.14f;
                eclipsePreset.sunEulerAngles = new Vector3(15f, 35f, 0f);
                eclipsePreset.ambientSky = UmbraPalette.AmbientSkyEclipse;
                eclipsePreset.ambientEquator = UmbraPalette.AmbientEquatorEclipse;
                eclipsePreset.ambientGround = UmbraPalette.AmbientGroundEclipse;
                eclipsePreset.fogColor = UmbraPalette.FogEclipse;
                eclipsePreset.fogDensity = 0.0068f;
            }
        }
    }
}
