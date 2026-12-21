using UnityEngine;

namespace UmbraReach.Data
{
    /// <summary>
    /// Single-source art bible palette derived from GDD §2.2 and Day/Eclipse reference artwork.
    /// Every procedural material, light, particle, and UI accent references this class.
    /// </summary>
    public static class UmbraPalette
    {
        // Day palette
        public static readonly Color HullWhiteDay = Hex("#E9EEF0");
        public static readonly Color GlassAccentDay = Hex("#5FD3C9");
        public static readonly Color WaterShallowDay = Hex("#2E9AA6");
        public static readonly Color WaterDeepDay = Hex("#0E3C4A");
        public static readonly Color BasaltCliffDay = Hex("#2F3A3D");
        public static readonly Color FoliageDay = Hex("#5C7440");
        public static readonly Color SandDay = Hex("#CDB98E");
        public static readonly Color HazeDay = Hex("#B7C9CF");
        public static readonly Color SunDay = Hex("#F4F1E8");
        public static readonly Color AmbientSkyDay = Hex("#9CC3CC");
        public static readonly Color AmbientEquatorDay = Hex("#4F7E86");
        public static readonly Color AmbientGroundDay = Hex("#22302F");
        public static readonly Color FogDay = Hex("#8FB4BC");
        public static readonly Color ShuttleRingDay = Hex("#E8F4F8");

        // Eclipse palette
        public static readonly Color HullWhiteEclipse = Hex("#8A8170");
        public static readonly Color GlassAccentEclipse = Hex("#9FE8C9");
        public static readonly Color WaterShallowEclipse = Hex("#0F2A2C");
        public static readonly Color WaterDeepEclipse = Hex("#050C0E");
        public static readonly Color BasaltCliffEclipse = Hex("#121616");
        public static readonly Color FoliageEclipse = Hex("#2A2E22");
        public static readonly Color SandEclipse = Hex("#3A3226");
        public static readonly Color HazeEclipse = Hex("#2B2A25");
        public static readonly Color SunEclipse = Hex("#C8732E");
        public static readonly Color AmbientSkyEclipse = Hex("#1A1410");
        public static readonly Color AmbientEquatorEclipse = Hex("#0E0B08");
        public static readonly Color AmbientGroundEclipse = Hex("#050505");
        public static readonly Color FogEclipse = Hex("#0B0907");
        public static readonly Color WindowGlowEclipse = Hex("#F2C46D");
        public static readonly Color ShuttleRingEclipse = Hex("#FFA640");

        // Gameplay semantic colors (color-coded rules: red moves, yellow stays, violet spreads, cyan helps)
        public static readonly Color HostileDay = Hex("#E5484D");
        public static readonly Color HostileEclipse = Hex("#FF5A5F");
        public static readonly Color AlertYellow = Hex("#F5C542");
        public static readonly Color BloomDay = Hex("#6B3FD9");
        public static readonly Color BloomEclipse = Hex("#9B6BFF");
        public static readonly Color BloomCrust = Hex("#1E0C3A");
        public static readonly Color HazardDay = Hex("#E8D43A");
        public static readonly Color HazardEclipse = Hex("#FFE94D");
        public static readonly Color HazardBlack = Hex("#16181A");
        public static readonly Color CrystalDay = Hex("#46E0FF");
        public static readonly Color CrystalEclipse = Hex("#7DEBFF");
        public static readonly Color SafeGreen = Hex("#3FE08D");
        public static readonly Color OfflineGrey = Hex("#5D6970");
        public static readonly Color PanelBackdrop = new Color(0.043f, 0.102f, 0.133f, 0.80f); // #0B1A22

        public static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.magenta;
        }
    }
}
