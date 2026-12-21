using UnityEngine;

namespace UmbraReach.Data
{
    [CreateAssetMenu(fileName = "LightingPreset", menuName = "Umbra Reach/Lighting Preset")]
    public class LightingPreset : ScriptableObject
    {
        [Header("Directional Sun (TRAPPIST-1)")]
        public Color sunColor = Color.white;
        public float sunIntensity = 1.3f;
        public Vector3 sunEulerAngles = new Vector3(50f, -30f, 0f);

        [Header("Gradient Ambient")]
        public Color ambientSky = Color.cyan;
        public Color ambientEquator = Color.gray;
        public Color ambientGround = Color.black;

        [Header("Fog")]
        public Color fogColor = Color.gray;
        public float fogDensity = 0.0035f;

        [Header("Material Accents")]
        public Color windowEmission = Color.black;
        public float windowEmissionIntensity = 0f;
        public Color shuttleRingEmission = Color.white;
        public float shuttleRingIntensity = 0.35f;
        public Color waterColor = Color.cyan;
        public Color waterDeepColor = Color.blue;
        public float bloomEmissionMultiplier = 1f;
    }
}
