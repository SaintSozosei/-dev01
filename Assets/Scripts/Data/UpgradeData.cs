using UnityEngine;

namespace UmbraReach.Data
{
    public enum UpgradeType
    {
        ExpandedO2Reserve,
        SolarFilm,
        ReinforcedHull,
        IonThrusters,
        CargoMagnet,
        BloomInhibitor
    }

    [CreateAssetMenu(fileName = "UpgradeData", menuName = "Umbra Reach/Upgrade Data")]
    public class UpgradeData : ScriptableObject
    {
        public UpgradeType type;
        public string displayName;
        public int shardCost = 4;
        [TextArea] public string effectSummary;
        [TextArea] public string tacticalNote;
    }
}
