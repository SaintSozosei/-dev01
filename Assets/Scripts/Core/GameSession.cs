using System;
using System.Collections.Generic;
using UnityEngine;
using UmbraReach.Data;

namespace UmbraReach.Core
{
    public enum RunOutcome
    {
        None,
        Win,
        Lose
    }

    public enum LoseReason
    {
        None,
        LifeSupportFailure,
        GridCollapse,
        ColonyOverrun
    }

    /// <summary>
    /// Persistent cross-scene data holder for difficulty, end-of-run stats, and user options.
    /// </summary>
    public static class GameSession
    {
        public static DifficultyTier SelectedDifficulty = DifficultyTier.Colonist;
        public static DifficultyProfile ActiveProfile;

        public static RunOutcome Outcome = RunOutcome.None;
        public static LoseReason LossReason = LoseReason.None;
        public static float ElapsedTimeSeconds;
        public static int SectorsSaved = 6;
        public static int TotalShardsCollected;
        public static int UpgradesBought;
        public static int DroneHitsTaken;
        public static int HighestStageReached = 1;

        public static bool SkipSplashOnNextMenuReturn;

        // PlayerPrefs Option Keys
        private const string PrefMasterVol = "UmbraReach_MasterVol";
        private const string PrefMusicVol = "UmbraReach_MusicVol";
        private const string PrefSfxVol = "UmbraReach_SfxVol";
        private const string PrefSpeedScale = "UmbraReach_SpeedScale";
        private const string PrefStrict4Way = "UmbraReach_Strict4Way";
        private const string PrefColorBlind = "UmbraReach_ColorBlind";
        private const string PrefScreenShake = "UmbraReach_ScreenShake";
        private const string PrefTutorialPrompts = "UmbraReach_TutorialPrompts";

        public static event Action OnOptionsChanged;

        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat(PrefMasterVol, 0.85f);
            set { PlayerPrefs.SetFloat(PrefMasterVol, Mathf.Clamp01(value)); SaveAndNotify(); }
        }

        public static float MusicVolume
        {
            get => PlayerPrefs.GetFloat(PrefMusicVol, 0.65f);
            set { PlayerPrefs.SetFloat(PrefMusicVol, Mathf.Clamp01(value)); SaveAndNotify(); }
        }

        public static float SfxVolume
        {
            get => PlayerPrefs.GetFloat(PrefSfxVol, 0.85f);
            set { PlayerPrefs.SetFloat(PrefSfxVol, Mathf.Clamp01(value)); SaveAndNotify(); }
        }

        public static float PlayerSpeedScale
        {
            get => PlayerPrefs.GetFloat(PrefSpeedScale, 1.0f);
            set { PlayerPrefs.SetFloat(PrefSpeedScale, Mathf.Clamp(value, 0.75f, 1.25f)); SaveAndNotify(); }
        }

        public static bool StrictFourWayMovement
        {
            get => PlayerPrefs.GetInt(PrefStrict4Way, 0) == 1;
            set { PlayerPrefs.SetInt(PrefStrict4Way, value ? 1 : 0); SaveAndNotify(); }
        }

        public static bool ColorBlindPatterns
        {
            get => PlayerPrefs.GetInt(PrefColorBlind, 0) == 1;
            set { PlayerPrefs.SetInt(PrefColorBlind, value ? 1 : 0); SaveAndNotify(); }
        }

        public static bool ScreenShakeEnabled
        {
            get => PlayerPrefs.GetInt(PrefScreenShake, 1) == 1;
            set { PlayerPrefs.SetInt(PrefScreenShake, value ? 1 : 0); SaveAndNotify(); }
        }

        public static bool ShowTutorialPrompts
        {
            get => PlayerPrefs.GetInt(PrefTutorialPrompts, 1) == 1;
            set { PlayerPrefs.SetInt(PrefTutorialPrompts, value ? 1 : 0); SaveAndNotify(); }
        }

        public static void ResetRunStats()
        {
            Outcome = RunOutcome.None;
            LossReason = LoseReason.None;
            ElapsedTimeSeconds = 0f;
            SectorsSaved = 6;
            TotalShardsCollected = 0;
            UpgradesBought = 0;
            DroneHitsTaken = 0;
            HighestStageReached = 1;
        }

        public static int ComputeStarRating()
        {
            if (Outcome != RunOutcome.Win) return 0;
            int stars = 1;
            if (SectorsSaved >= 4) stars++;
            if (ElapsedTimeSeconds < 14f * 60f) stars++;
            return stars;
        }

        public static string GetLossReasonHeadline(LoseReason reason)
        {
            return reason switch
            {
                LoseReason.LifeSupportFailure => "Life support failure — Colony O2 depleted.",
                LoseReason.GridCollapse => "Grid collapse — Station power remained at 0% for 10 seconds.",
                LoseReason.ColonyOverrun => "Colony overrun — 4 of 6 sectors consumed by Umbral Bloom.",
                _ => "Meridian Station signal lost."
            };
        }

        private static void SaveAndNotify()
        {
            PlayerPrefs.Save();
            OnOptionsChanged?.Invoke();
        }
    }
}
