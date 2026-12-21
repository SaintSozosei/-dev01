using UnityEngine;

namespace UmbraReach.Data
{
    [CreateAssetMenu(fileName = "ShuttleStats", menuName = "Umbra Reach/Shuttle Stats")]
    public class ShuttleStats : ScriptableObject
    {
        [Header("Flight Plane")]
        [Tooltip("Fixed Y altitude for gameplay flight (matches scene1.glb FlightPlane at Y=16).")]
        public float flightHeight = 16f;

        [Header("Speed & Handling")]
        public float baseSpeed = 8f;
        public float boostMultiplier = 1.6f;
        public float acceleration = 30f;
        public float boostEnergyPerSecond = 3f;

        [Header("Visual Banking & Hover")]
        public float maxYawRateDegPerSec = 540f;
        public float maxRollAngle = 25f;
        public float maxPitchAngle = 8f;
        public float hoverAmplitude = 0.15f;
        public float hoverFrequency = 0.8f;

        [Header("Collision & Invulnerability")]
        public float wallThudSpeedThreshold = 6f;
        public float droneHitEnergyDamage = 8f;
        public float droneKnockbackImpulse = 6f;
        public float swarmHitO2Damage = 6f;
        public float invulnerabilityDuration = 1.0f;

        [Header("Playable Map Bounds (120 x 160)")]
        public Vector2 minBounds = new Vector2(-60f, -80f);
        public Vector2 maxBounds = new Vector2(60f, 80f);
        public float boundaryWarningMargin = 6f;
    }
}
