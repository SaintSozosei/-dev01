using System.Collections.Generic;
using UnityEngine;
using UmbraReach.Data;

namespace UmbraReach.Plague
{
    public enum HexBiome
    {
        ArmoredSealed, // H0 Core Citadel: -50% after unseal without Total Convergence / Apex Bio-Film
        AirHub,        // H1 East Landing Pads: -40% without Air Vectors
        Signal,        // H2 Relay Ridge: +18% global Purge speed while uninfected without Signal Ghost
        BioFlora,      // H3 Garden Terraces: +35% natural Bloom speed (great Patient Zero)
        Aquatic,       // H4 West River Basin: -35% until Tidal Currents (+25% & 2x river seeding)
        ColdWet,       // H5 Hydro Docks: -45% until Cryo-Membrane (spawns richer BP bubbles)
        ThermalToxic,  // H6 Canyon Vent Floor: -60% until Sulfur Shell
    }

    /// <summary>
    /// One of the 7 hexagonal sectors on the Umbra Reach strategic board (Hex_0_Center + 6 outer hexes).
    /// Supports exact pointy-top hexagon hit-testing, random point sampling inside the hex,
    /// biome resistance conditions, sleek ground-hugging hexagonal perimeter rings + subtle hex tint, and Bloom prop growth.
    /// </summary>
    public class SectorNode : MonoBehaviour
    {
        public int sectorIndex = 0;            // 0..6 (0 = Hex_0_Center Core Citadel, 1..6 = outer ring)
        public string hexNodeName = "Hex_0_Center";
        public string sectorName = "Core Citadel";
        public HexBiome biome = HexBiome.ArmoredSealed;
        public Vector2 centerXZ;
        public Vector2 sizeXZ = new Vector2(103.923f, 120f);
        public bool isHex = true;
        public float hexCircumradius = 60f;
        public float badgeHeight = 22f;
        public float groundY = 12f;
        public bool isCore;                    // Hex_0_Center, locked behind the Quarantine Barrier until Stage 2
        public List<SectorNode> neighbors = new List<SectorNode>();

        [Header("Visuals")]
        public Renderer auraRenderer;
        public LineRenderer hexRingRenderer;
        public List<Transform> bloomProps = new List<Transform>();

        public float Bloom { get; private set; }
        public bool IsConverted { get; private set; }
        public bool IsInfected => Bloom > 0.001f || IsConverted;
        public float SuppressedTimer { get; set; }
        public float GrowthPerSecond { get; set; }
        public int NextMilestone { get; set; }

        public float HexInradius => hexCircumradius * 0.8660254f; // R * sqrt(3)/2
        public Vector3 BadgeAnchor => new Vector3(centerXZ.x, badgeHeight, centerXZ.y);
        public Vector3 Center(float y) => new Vector3(centerXZ.x, y, centerXZ.y);

        // Pointy-top hex edge normals (0, 60, 120, 180, 240, 300 degrees) in XZ plane
        private static readonly Vector2[] HexNormals =
        {
            new Vector2( 1f,        0f),
            new Vector2( 0.5f,      0.8660254f),
            new Vector2(-0.5f,      0.8660254f),
            new Vector2(-1f,        0f),
            new Vector2(-0.5f,     -0.8660254f),
            new Vector2( 0.5f,     -0.8660254f),
        };

        private readonly List<Vector3> _propScale = new List<Vector3>();
        private MaterialPropertyBlock _mpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            AssignDefaultBiome();
            _mpb = new MaterialPropertyBlock();
            _propScale.Clear();
            foreach (Transform t in bloomProps) _propScale.Add(t != null ? t.localScale : Vector3.one);
            Refresh();
        }

        public void AssignDefaultBiome()
        {
            switch (sectorIndex)
            {
                case 0: biome = HexBiome.ArmoredSealed; break;
                case 1: biome = HexBiome.AirHub; break;
                case 2: biome = HexBiome.Signal; break;
                case 3: biome = HexBiome.BioFlora; break;
                case 4: biome = HexBiome.Aquatic; break;
                case 5: biome = HexBiome.ColdWet; break;
                case 6: biome = HexBiome.ThermalToxic; break;
            }
        }

        public string BiomeTag
        {
            get
            {
                switch (biome)
                {
                    case HexBiome.ArmoredSealed: return "ARMORED";
                    case HexBiome.AirHub: return "AIR HUB";
                    case HexBiome.Signal: return "SIGNAL";
                    case HexBiome.BioFlora: return "BIO-FLORA";
                    case HexBiome.Aquatic: return "AQUATIC";
                    case HexBiome.ColdWet: return "COLD/WET";
                    case HexBiome.ThermalToxic: return "THERMAL";
                    default: return "STANDARD";
                }
            }
        }

        public string BiomeShortSummary
        {
            get
            {
                switch (biome)
                {
                    case HexBiome.ArmoredSealed: return "Sealed until Stage 2; -50% armored hull resistance.";
                    case HexBiome.AirHub: return "Purge Shuttle hub; -40% ground spread without Air Vectors.";
                    case HexBiome.Signal: return "Stage 2 Relay Console; +18% global Purge speed while clean.";
                    case HexBiome.BioFlora: return "Humid alien flora; +35% natural Bloom growth.";
                    case HexBiome.Aquatic: return "River basin; -35% spread until Tidal Currents (+25% & fast river jump).";
                    case HexBiome.ColdWet: return "Cold coastal docks; -45% spread until Cryo-Membrane (richer BP bubbles).";
                    case HexBiome.ThermalToxic: return "Hazard vent floor; -60% thermal suppression until Sulfur Shell.";
                    default: return "";
                }
            }
        }

        /// <summary>Effective Bloom growth multiplier for this hex given current evolved traits.</summary>
        public float GetBiomeGrowthMultiplier(EvolutionTreeManager evo)
        {
            bool biofilm = evo != null && evo.ApexBioFilm;
            switch (biome)
            {
                case HexBiome.ArmoredSealed:
                    if (evo != null && evo.TotalConvergence) return 1.15f;
                    return biofilm ? 0.75f : 0.50f;
                case HexBiome.AirHub:
                    if (evo != null && evo.AirVectors) return 1.15f;
                    return biofilm ? 0.80f : 0.60f;
                case HexBiome.Signal:
                    return 1.0f;
                case HexBiome.BioFlora:
                    return 1.35f;
                case HexBiome.Aquatic:
                    if (evo != null && evo.TidalCurrents) return 1.25f;
                    return biofilm ? 0.82f : 0.65f;
                case HexBiome.ColdWet:
                    if (evo != null && evo.CryoMembrane) return 1.10f;
                    return biofilm ? 0.78f : 0.55f;
                case HexBiome.ThermalToxic:
                    if (evo != null && evo.SulfurShell) return 1.05f;
                    return biofilm ? 0.70f : 0.40f;
                default:
                    return 1f;
            }
        }

        /// <summary>True when this hex has been adapted for (or has a natural bonus like Bio-Flora).</summary>
        public bool IsAdapted(EvolutionTreeManager evo)
        {
            switch (biome)
            {
                case HexBiome.BioFlora: return true;
                case HexBiome.ArmoredSealed: return evo != null && (evo.TotalConvergence || evo.ApexBioFilm);
                case HexBiome.AirHub: return evo != null && evo.AirVectors;
                case HexBiome.Signal: return IsInfected || (evo != null && evo.SignalGhost);
                case HexBiome.Aquatic: return evo != null && evo.TidalCurrents;
                case HexBiome.ColdWet: return evo != null && evo.CryoMembrane;
                case HexBiome.ThermalToxic: return evo != null && evo.SulfurShell;
                default: return true;
            }
        }

        /// <summary>
        /// Returns an amber warning line + recommended Evolution Trait ID when this hex's biome condition
        /// is currently slowing Bloom or accelerating Purge.
        /// </summary>
        public bool TryGetResistanceWarning(EvolutionTreeManager evo, out string warning, out string recommendedTraitId)
        {
            warning = "";
            recommendedTraitId = null;
            switch (biome)
            {
                case HexBiome.ArmoredSealed:
                    if (evo == null || !evo.TotalConvergence)
                    {
                        float mult = GetBiomeGrowthMultiplier(evo);
                        int pen = Mathf.RoundToInt((1f - mult) * 100f);
                        warning = $"SLOWED BY: ARMORED (-{pen}%) — needs Total Convergence";
                        recommendedTraitId = "total_convergence";
                        return true;
                    }
                    break;
                case HexBiome.AirHub:
                    if (evo == null || !evo.AirVectors)
                    {
                        float mult = GetBiomeGrowthMultiplier(evo);
                        int pen = Mathf.RoundToInt((1f - mult) * 100f);
                        warning = $"BLOCKED BY: AIR HUB (-{pen}%) — needs Air Vectors";
                        recommendedTraitId = "air_vectors";
                        return true;
                    }
                    break;
                case HexBiome.Signal:
                    if (!IsInfected && (evo == null || !evo.SignalGhost))
                    {
                        warning = "ALERT: SIGNAL (+18% Purge speed) — needs Signal Ghost";
                        recommendedTraitId = "signal_ghost";
                        return true;
                    }
                    break;
                case HexBiome.Aquatic:
                    if (evo == null || !evo.TidalCurrents)
                    {
                        float mult = GetBiomeGrowthMultiplier(evo);
                        int pen = Mathf.RoundToInt((1f - mult) * 100f);
                        warning = $"SLOWED BY: AQUATIC (-{pen}%) — needs Tidal Currents";
                        recommendedTraitId = "tidal_currents";
                        return true;
                    }
                    break;
                case HexBiome.ColdWet:
                    if (evo == null || !evo.CryoMembrane)
                    {
                        float mult = GetBiomeGrowthMultiplier(evo);
                        int pen = Mathf.RoundToInt((1f - mult) * 100f);
                        warning = $"SLOWED BY: COLD / WET (-{pen}%) — needs Cryo-Membrane";
                        recommendedTraitId = "cryo_membrane";
                        return true;
                    }
                    break;
                case HexBiome.ThermalToxic:
                    if (evo == null || !evo.SulfurShell)
                    {
                        float mult = GetBiomeGrowthMultiplier(evo);
                        int pen = Mathf.RoundToInt((1f - mult) * 100f);
                        warning = $"BLOCKED BY: THERMAL (-{pen}%) — needs Sulfur Shell";
                        recommendedTraitId = "sulfur_shell";
                        return true;
                    }
                    break;
            }
            return false;
        }

        public bool Contains(Vector3 worldPos)
        {
            float dx = worldPos.x - centerXZ.x;
            float dz = worldPos.z - centerXZ.y;
            if (!isHex)
            {
                return Mathf.Abs(dx) <= sizeXZ.x * 0.5f && Mathf.Abs(dz) <= sizeXZ.y * 0.5f;
            }

            float maxR = HexInradius;
            for (int i = 0; i < HexNormals.Length; i++)
            {
                if (dx * HexNormals[i].x + dz * HexNormals[i].y > maxR)
                    return false;
            }
            return true;
        }

        public Vector3 RandomPoint(float y, float shrink = 0.72f)
        {
            if (!isHex)
            {
                return new Vector3(
                    centerXZ.x + Random.Range(-0.5f, 0.5f) * sizeXZ.x * shrink,
                    y,
                    centerXZ.y + Random.Range(-0.5f, 0.5f) * sizeXZ.y * shrink);
            }

            float lim = HexInradius * shrink;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                float rx = Random.Range(-lim, lim);
                float rz = Random.Range(-hexCircumradius * shrink, hexCircumradius * shrink);
                bool inside = true;
                for (int i = 0; i < HexNormals.Length; i++)
                {
                    if (rx * HexNormals[i].x + rz * HexNormals[i].y > lim)
                    {
                        inside = false;
                        break;
                    }
                }
                if (inside) return new Vector3(centerXZ.x + rx, y, centerXZ.y + rz);
            }
            return new Vector3(centerXZ.x, y, centerXZ.y);
        }

        public void SetBloom(float value)
        {
            if (IsConverted) return;
            Bloom = Mathf.Clamp(value, 0f, 100f);
        }

        public bool AddBloom(float delta)
        {
            if (IsConverted) return false;
            if (delta > 0f && Bloom <= 0.001f) return false;
            Bloom = Mathf.Clamp(Bloom + delta, 0f, 100f);
            if (Bloom >= 100f)
            {
                IsConverted = true;
                Bloom = 100f;
                return true;
            }
            return false;
        }

        private void Update()
        {
            if (SuppressedTimer > 0f) SuppressedTimer -= Time.deltaTime;
            Refresh();
        }

        private void Refresh()
        {
            float t = Bloom / 100f;
            var om = OutbreakManager.Instance;
            var pq = PhaseQuestManager.Instance;
            bool selected = om != null && om.Selected == this;
            bool sealedCore = isCore && pq != null && pq.Current != Phase.TotalConvergence && pq.Current != Phase.Won;

            // Bloom props scale organically with infection %
            for (int i = 0; i < bloomProps.Count; i++)
            {
                if (bloomProps[i] == null) continue;
                float s = IsInfected ? Mathf.Lerp(0.25f, 1.15f, t) : 0.18f;
                bloomProps[i].localScale = _propScale.Count > i ? _propScale[i] * s : Vector3.one * s;
            }

            // Compute sleek hexagonal ring & subtle surface tint colors (terrain always stays the star)
            Color tint;
            Color ringColor;
            float ringWidth = selected ? 2.3f : 1.35f;
            bool stage2RelayHex = sectorIndex == 2 && pq != null && pq.Current == Phase.BreachQuarantine;

            if (sealedCore)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.2f);
                tint = new Color(0.24f, 0.86f, 1f, 0.03f + 0.025f * k);
                ringColor = Color.Lerp(new Color(0.24f, 0.86f, 1f, 0.72f), new Color(1f, 0.42f, 0.46f, 0.88f), k * 0.4f);
                ringWidth = 2.0f;
            }
            else if (stage2RelayHex)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.5f);
                tint = Color.Lerp(new Color(1f, 0.72f, 0.22f, 0.07f), new Color(0.95f, 0.52f, 0.95f, 0.11f), t * 0.5f);
                tint.a += 0.035f * k;
                ringColor = Color.Lerp(new Color(1f, 0.78f, 0.24f, 0.95f), Color.white, 0.22f * k);
                ringWidth = 2.6f + 0.4f * k;
            }
            else if (IsConverted)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.0f + sectorIndex);
                tint = Color.Lerp(UmbraPalette.BloomDay, UmbraPalette.BloomEclipse, 0.55f + 0.3f * k);
                tint.a = 0.15f;
                ringColor = Color.Lerp(UmbraPalette.BloomEclipse, new Color(1f, 0.36f, 0.92f, 1f), 0.35f + 0.35f * k);
                ringColor.a = 0.94f;
                ringWidth = selected ? 2.6f : 1.95f;
            }
            else if (!IsInfected)
            {
                bool waitingPick = om != null && om.PatientZero == null;
                float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.4f + sectorIndex);
                tint = waitingPick ? new Color(0.37f, 0.83f, 0.79f, 0.025f + 0.025f * k) : new Color(0.37f, 0.83f, 0.79f, 0.01f);
                ringColor = selected
                    ? new Color(0.45f, 0.95f, 1f, 0.92f)
                    : (waitingPick ? new Color(0.42f, 0.88f, 0.86f, 0.45f + 0.22f * k) : new Color(0.38f, 0.76f, 0.78f, 0.32f));
            }
            else
            {
                float speed = Mathf.Lerp(2.0f, 6.0f, t);
                float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * speed + sectorIndex);
                Color violetMagenta = Color.Lerp(UmbraPalette.BloomDay, new Color(0.92f, 0.28f, 0.86f, 1f), t);
                tint = Color.Lerp(UmbraPalette.BloomDay, violetMagenta, k);
                tint.a = Mathf.Lerp(0.035f, 0.145f, t) + 0.025f * k;
                ringColor = Color.Lerp(UmbraPalette.BloomEclipse, new Color(1f, 0.35f, 0.88f, 1f), t * (0.5f + 0.5f * k));
                ringColor.a = Mathf.Lerp(0.55f, 0.94f, t);
                ringWidth = selected ? 2.5f : Mathf.Lerp(1.45f, 2.1f, t);
            }

            if (SuppressedTimer > 0f)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 10f);
                ringColor = Color.Lerp(ringColor, new Color(0.27f, 0.88f, 1f, 1f), 0.45f + 0.4f * k);
                tint = Color.Lerp(tint, new Color(0.27f, 0.88f, 1f, tint.a + 0.08f), 0.4f * k);
            }

            if (auraRenderer != null)
            {
                auraRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, tint);
                auraRenderer.SetPropertyBlock(_mpb);
            }

            if (hexRingRenderer != null)
            {
                hexRingRenderer.startColor = ringColor;
                hexRingRenderer.endColor = ringColor;
                hexRingRenderer.widthMultiplier = ringWidth;
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = isCore ? Color.cyan : new Color(0.65f, 0.42f, 1f);
            Vector3 prev = Vector3.zero;
            for (int i = 0; i <= 6; i++)
            {
                float rad = (30f + i * 60f) * Mathf.Deg2Rad;
                Vector3 pt = new Vector3(centerXZ.x + hexCircumradius * Mathf.Cos(rad), groundY + 1f, centerXZ.y + hexCircumradius * Mathf.Sin(rad));
                if (i > 0) Gizmos.DrawLine(prev, pt);
                prev = pt;
            }
        }
    }
}
