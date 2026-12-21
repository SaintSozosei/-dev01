using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using UmbraReach.Core;
using UmbraReach.Data;

namespace UmbraReach.Plague
{
    /// <summary>Strict phase chain (GDD §3.6).</summary>
    public enum Phase { PatientZero, Outbreak, BreachQuarantine, TotalConvergence, Won, Lost }

    public enum NewsTone { Info, Bloom, Warning, Critical, Good }

    /// <summary>Anything the mouse or the Command Reticle can activate (bubbles, Purge shuttles, Relay Console).</summary>
    public interface IClickable
    {
        void OnPrimaryAction();
        string HoverLabel { get; }
        bool IsClickable { get; }
    }

    /// <summary>Global headline bus feeding the Breaking News ticker.</summary>
    /// <summary>
    /// Forces invariant number formatting ("12.5%", never "12,5 %") for every thread, whatever the OS locale.
    /// Root cause of the comma-decimal numbers seen on a Turkish-locale machine.
    /// </summary>
    public static class PlagueCulture
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            var c = System.Globalization.CultureInfo.InvariantCulture;
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = c;
            System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = c;
            System.Globalization.CultureInfo.CurrentCulture = c;
            System.Globalization.CultureInfo.CurrentUICulture = c;
        }

        public static string Pct(float v, int decimals = 0) =>
            v.ToString(decimals <= 0 ? "0" : "0." + new string('0', decimals), System.Globalization.CultureInfo.InvariantCulture) + "%";
    }

    public static class PlagueNews
    {
        public static event Action<string, NewsTone, bool> OnHeadline;

        public static void Post(string text, NewsTone tone = NewsTone.Info, bool urgent = false)
        {
            OnHeadline?.Invoke(text, tone, urgent);
        }

        public static Color ToneColor(NewsTone tone)
        {
            switch (tone)
            {
                case NewsTone.Bloom: return UmbraPalette.BloomEclipse;
                case NewsTone.Warning: return UmbraPalette.AlertYellow;
                case NewsTone.Critical: return UmbraPalette.HostileEclipse;
                case NewsTone.Good: return UmbraPalette.GlassAccentEclipse;
                default: return UmbraPalette.HullWhiteDay;
            }
        }
    }

    /// <summary>Cross-scene run result and stats for the EndScreen.</summary>
    public static class PlagueSession
    {
        public static bool HasResult;
        public static bool Won;
        public static string Headline = "";
        public static string Reason = "";
        public static float TimeSeconds;
        public static string PatientZero = "—";
        public static float FinalBloom;
        public static float FinalPurge;
        public static int BioPointsEarned;
        public static int BioPointsSpent;
        public static int UpgradesBought;
        public static int BubblesPopped;
        public static int ShuttlesJammed;
        public static int SectorsConverted;
        public static float PeakAlert;
        public static int AlignStealth;
        public static int AlignSwarm;
        public static int AlignDominion;
        public static string EndingArchetype = "";
        public static string EndingArchetypeTag = "";

        public static void Reset()
        {
            HasResult = false; Won = false; Headline = ""; Reason = ""; TimeSeconds = 0f; PatientZero = "—";
            FinalBloom = 0f; FinalPurge = 0f; BioPointsEarned = 0; BioPointsSpent = 0; UpgradesBought = 0;
            BubblesPopped = 0; ShuttlesJammed = 0; SectorsConverted = 0; PeakAlert = 0f;
            AlignStealth = 0; AlignSwarm = 0; AlignDominion = 0;
            EndingArchetype = ""; EndingArchetypeTag = "";
        }
    }

    /// <summary>
    /// Safe centralized scene transition helper guaranteeing Time.timeScale = 1, cleared UI/audio pause locks,
    /// and reset adaptive audio tension across MainMenu, ColonyOutpost_Level1, and EndScreen.
    /// </summary>
    public static class PlagueSceneFlow
    {
        public const string MainMenuScene = "MainMenu";
        public const string Level1Scene = "ColonyOutpost_Level1";
        public const string EndScreenScene = "EndScreen";

        public static void Load(string sceneName)
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            PlagueUIBlocker.Clear();
            bool menuOrEnd = sceneName != Level1Scene;
            UmbraReach.Audio.ProceduralAudioManager.Instance?.ResetAdaptiveState(menuOrEnd);
            UnityEngine.SceneManagement.SceneManager.LoadScene(sceneName);
        }
    }

    /// <summary>Difficulty preset values (GDD §3.7), keyed off the existing GameSession.SelectedDifficulty.</summary>
    public static class PlagueDifficulty
    {
        public static float PurgeMultiplier => Pick(0.8f, 1.0f, 1.25f);
        public static float BloomMultiplier => Pick(1.15f, 1.0f, 0.9f);
        public static int StartingBioPoints => GameSession.SelectedDifficulty == DifficultyTier.Cadet ? 7
                                             : GameSession.SelectedDifficulty == DifficultyTier.Commander ? 3 : 5;
        public static string Name => GameSession.SelectedDifficulty.ToString();

        private static float Pick(float cadet, float colonist, float commander)
        {
            switch (GameSession.SelectedDifficulty)
            {
                case DifficultyTier.Cadet: return cadet;
                case DifficultyTier.Commander: return commander;
                default: return colonist;
            }
        }
    }

    /// <summary>
    /// Tracks interactive UI Toolkit panels so world clicks are ignored when the pointer is over the HUD.
    /// </summary>
    public static class PlagueUIBlocker
    {
        private static readonly List<VisualElement> Elements = new List<VisualElement>();

        public static void Register(VisualElement e)
        {
            if (e != null && !Elements.Contains(e)) Elements.Add(e);
        }

        public static void Clear() => Elements.Clear();

        public static bool IsPointerOverUI(Vector2 screenPos)
        {
            for (int i = Elements.Count - 1; i >= 0; i--)
            {
                VisualElement e = Elements[i];
                if (e == null || e.panel == null) { Elements.RemoveAt(i); continue; }
                if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.visibility == Visibility.Hidden) continue;
                Vector2 p = RuntimePanelUtils.ScreenToPanel(e.panel, new Vector2(screenPos.x, Screen.height - screenPos.y));
                if (e.worldBound.Contains(p)) return true;
            }
            return false;
        }
    }

    /// <summary>Small helpers shared by the Plague scripts.</summary>
    public static class PlagueUtil
    {
        public static Vector3 Bezier(Vector3 a, Vector3 control, Vector3 b, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * control + t * t * b;
        }

        public static Material MakeRuntimeGlow(Material template, Color color, float intensity)
        {
            Material m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * intensity);
            }
            return m;
        }

        public static void Sfx(Action<UmbraReach.Audio.ProceduralAudioManager> play)
        {
            var a = UmbraReach.Audio.ProceduralAudioManager.Instance;
            if (a != null) play(a);
        }
    }
}
