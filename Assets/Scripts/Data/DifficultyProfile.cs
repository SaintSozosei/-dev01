using UnityEngine;

namespace UmbraReach.Data
{
    public enum DifficultyTier
    {
        Cadet = 0,
        Colonist = 1,
        Commander = 2
    }

    [CreateAssetMenu(fileName = "DifficultyProfile", menuName = "Umbra Reach/Difficulty Profile")]
    public class DifficultyProfile : ScriptableObject
    {
        public DifficultyTier tier = DifficultyTier.Colonist;
        public string displayName = "Colonist";
        [TextArea] public string summary = "Balanced colony pressure. Standard drain and drone speed.";

        [Header("Resource Economy")]
        public float startingO2 = 100f;
        public float startingEnergy = 60f;
        public float o2DrainMultiplier = 1.0f;

        [Header("Anomaly Spread")]
        public float bloomSpreadBaseRate = 0.40f;

        [Header("Enemy Speeds")]
        public float wardenPatrolSpeed = 5f;
        public float wardenChaseSpeed = 7.5f;
        public float swarmChaseSpeed = 6.5f;

        [Header("Hazard Vents")]
        public float ventActiveDuration = 3f;
        public float ventOffDuration = 4f;

        [Header("Cycle")]
        public float eclipseDuration = 60f;
        public float lateEclipseDuration = 75f;

        public static DifficultyProfile CreateRuntimeFallback(DifficultyTier tier)
        {
            var profile = CreateInstance<DifficultyProfile>();
            profile.tier = tier;
            switch (tier)
            {
                case DifficultyTier.Cadet:
                    profile.displayName = "Cadet";
                    profile.summary = "Lower O2 drain · Slower Bloom & drones · Extra starting Energy.";
                    profile.startingEnergy = 75f;
                    profile.o2DrainMultiplier = 0.75f;
                    profile.bloomSpreadBaseRate = 0.30f;
                    profile.wardenPatrolSpeed = 4f;
                    profile.wardenChaseSpeed = 6f;
                    profile.swarmChaseSpeed = 5f;
                    profile.ventActiveDuration = 2f;
                    profile.ventOffDuration = 5f;
                    profile.eclipseDuration = 55f;
                    profile.lateEclipseDuration = 70f;
                    break;
                case DifficultyTier.Commander:
                    profile.displayName = "Commander";
                    profile.summary = "Higher O2 drain · Faster Bloom · Drones outrun base shuttle speed.";
                    profile.startingEnergy = 45f;
                    profile.o2DrainMultiplier = 1.3f;
                    profile.bloomSpreadBaseRate = 0.55f;
                    profile.wardenPatrolSpeed = 6f;
                    profile.wardenChaseSpeed = 9f;
                    profile.swarmChaseSpeed = 8f;
                    profile.ventActiveDuration = 4f;
                    profile.ventOffDuration = 3f;
                    profile.eclipseDuration = 65f;
                    profile.lateEclipseDuration = 80f;
                    break;
                default:
                    profile.displayName = "Colonist";
                    profile.summary = "Intended survival balance. Manage O2, Energy, and 6 colony sectors.";
                    profile.startingEnergy = 60f;
                    profile.o2DrainMultiplier = 1.0f;
                    profile.bloomSpreadBaseRate = 0.40f;
                    profile.wardenPatrolSpeed = 5f;
                    profile.wardenChaseSpeed = 7.5f;
                    profile.swarmChaseSpeed = 6.5f;
                    profile.ventActiveDuration = 3f;
                    profile.ventOffDuration = 4f;
                    profile.eclipseDuration = 60f;
                    profile.lateEclipseDuration = 75f;
                    break;
            }
            return profile;
        }
    }
}
