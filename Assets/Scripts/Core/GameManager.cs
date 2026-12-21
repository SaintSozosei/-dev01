using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UmbraReach.Audio;
using UmbraReach.Colony;
using UmbraReach.Data;
using UmbraReach.Quest;
using UmbraReach.Resources;

namespace UmbraReach.Core
{
    public enum GameState
    {
        Briefing,
        Playing,
        Paused,
        Shop,
        Won,
        Lost
    }

    /// <summary>
    /// Central level coordinator: owns GameState, Time.timeScale, single-place loss priority
    /// (O2 > Grid Collapse > Colony Overrun), LANTERN comms feed, and debug hotkeys (F1-F5).
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Scene Names")]
        [SerializeField] private string mainMenuSceneName = "MainMenu";
        [SerializeField] private string levelSceneName = "ColonyOutpost_Level1";
        [SerializeField] private string endScreenSceneName = "EndScreen";

        [Header("Difficulty Profiles")]
        [SerializeField] private DifficultyProfile cadetProfile;
        [SerializeField] private DifficultyProfile colonistProfile;
        [SerializeField] private DifficultyProfile commanderProfile;

        [Header("Startup")]
        [SerializeField] private bool showBriefingOnStart = true;

        public GameState State { get; private set; } = GameState.Playing;
        public DifficultyProfile ActiveDifficulty { get; private set; }
        public float ElapsedSeconds { get; private set; }
        public IReadOnlyList<string> CommsHistory => _commsHistory;

        public event Action<GameState> OnStateChanged;
        public event Action<string> OnLanternMessage;
        public event Action<bool> OnColonyMapToggled;

        public bool IsColonyMapOpen { get; private set; }

        private readonly List<string> _commsHistory = new List<string>();
        private ResourceManager _resources;
        private AnomalyManager _anomaly;
        private CycleManager _cycle;
        private QuestManager _quest;
        private bool _endTriggered;
        private float _endSequenceTimer;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            ResolveDifficulty();
            GameSession.ResetRunStats();
            GameSession.ActiveProfile = ActiveDifficulty;
        }

        private void Start()
        {
            _resources = FindAnyObjectByType<ResourceManager>();
            _anomaly = FindAnyObjectByType<AnomalyManager>();
            _cycle = FindAnyObjectByType<CycleManager>();
            _quest = FindAnyObjectByType<QuestManager>();

            _resources?.ApplyDifficulty(ActiveDifficulty);
            _anomaly?.ApplyDifficulty(ActiveDifficulty);
            _cycle?.ApplyDifficulty(ActiveDifficulty);

            if (showBriefingOnStart && GameSession.ShowTutorialPrompts)
            {
                SetState(GameState.Briefing);
            }
            else
            {
                SetState(GameState.Playing);
                PostLanternMessage("LANTERN online. Recover 3 Power Cells across the canyon to restore the Spire Relay.");
            }
        }

        private void Update()
        {
            HandleGlobalInput();

            if (State == GameState.Playing)
            {
                ElapsedSeconds += Time.deltaTime;
                GameSession.ElapsedTimeSeconds = ElapsedSeconds;
                EvaluateLossPriority();
            }
            else if (_endTriggered)
            {
                _endSequenceTimer -= Time.unscaledDeltaTime;
                if (_endSequenceTimer <= 0f)
                {
                    _endTriggered = false;
                    Time.timeScale = 1f;
                    LoadEndScreen();
                }
            }
        }

        private void ResolveDifficulty()
        {
            ActiveDifficulty = GameSession.SelectedDifficulty switch
            {
                DifficultyTier.Cadet => cadetProfile != null ? cadetProfile : DifficultyProfile.CreateRuntimeFallback(DifficultyTier.Cadet),
                DifficultyTier.Commander => commanderProfile != null ? commanderProfile : DifficultyProfile.CreateRuntimeFallback(DifficultyTier.Commander),
                _ => colonistProfile != null ? colonistProfile : DifficultyProfile.CreateRuntimeFallback(DifficultyTier.Colonist)
            };
        }

        private void HandleGlobalInput()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (State == GameState.Playing)
            {
                if (kb.tabKey.wasPressedThisFrame)
                {
                    SetColonyMapOpen(!IsColonyMapOpen);
                }
                else if (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame)
                {
                    if (IsColonyMapOpen)
                        SetColonyMapOpen(false);
                    else
                        SetState(GameState.Paused);
                }
            }
            else if (State == GameState.Paused)
            {
                if (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame)
                    SetState(GameState.Playing);
            }
            else if (State == GameState.Shop)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                    SetState(GameState.Playing);
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            HandleDebugHotkeys(kb);
#endif
        }

        private void HandleDebugHotkeys(Keyboard kb)
        {
            if (State != GameState.Playing) return;

            if (kb.f1Key.wasPressedThisFrame)
            {
                _resources?.AddShards(10);
                PostLanternMessage("[DEBUG] +10 Crystal Shards granted.");
            }
            else if (kb.f2Key.wasPressedThisFrame)
            {
                _resources?.FillAllResources();
                PostLanternMessage("[DEBUG] O2 and Energy refilled to 100%.");
            }
            else if (kb.f3Key.wasPressedThisFrame)
            {
                _quest?.DebugAdvanceStage();
            }
            else if (kb.f4Key.wasPressedThisFrame)
            {
                _cycle?.ForceEclipseNow();
                PostLanternMessage("[DEBUG] Eclipse forced.");
            }
            else if (kb.f5Key.wasPressedThisFrame)
            {
                _resources?.SetOxygenZeroDebug();
            }
        }

        /// <summary>
        /// Single-place loss check with GDD §3.10 priority: O2 > Grid Collapse > Colony Overrun.
        /// </summary>
        private void EvaluateLossPriority()
        {
            if (_endTriggered) return;

            if (_resources != null && _resources.Oxygen <= 0f)
            {
                TriggerLoss(LoseReason.LifeSupportFailure);
                return;
            }

            if (_resources != null && _resources.GridCollapseTriggered)
            {
                TriggerLoss(LoseReason.GridCollapse);
                return;
            }

            if (_anomaly != null && _anomaly.LostSectorCount >= 4)
            {
                TriggerLoss(LoseReason.ColonyOverrun);
            }
        }

        public void SetState(GameState next)
        {
            State = next;
            if (next != GameState.Playing && IsColonyMapOpen)
                SetColonyMapOpen(false);

            Time.timeScale = (next == GameState.Paused || next == GameState.Shop || next == GameState.Briefing) ? 0f : 1f;
            OnStateChanged?.Invoke(State);
        }

        public void DismissBriefing()
        {
            if (State != GameState.Briefing) return;
            SetState(GameState.Playing);
            PostLanternMessage("KESTREL cleared for launch. Recover 3 Power Cells across the canyon.");
        }

        public void OpenShop()
        {
            if (State != GameState.Playing) return;
            ProceduralAudioManager.Instance?.PlayUiClick();
            SetState(GameState.Shop);
        }

        public void CloseShop()
        {
            if (State != GameState.Shop) return;
            ProceduralAudioManager.Instance?.PlayUiClick();
            SetState(GameState.Playing);
        }

        public void TogglePause()
        {
            if (State == GameState.Playing) SetState(GameState.Paused);
            else if (State == GameState.Paused) SetState(GameState.Playing);
        }

        public void SetColonyMapOpen(bool open)
        {
            if (IsColonyMapOpen == open) return;
            IsColonyMapOpen = open;
            ProceduralAudioManager.Instance?.PlayUiClick();
            OnColonyMapToggled?.Invoke(IsColonyMapOpen);
        }

        public void PostLanternMessage(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            string stamped = $"[{FormatTime(ElapsedSeconds)}] {text}";
            _commsHistory.Add(stamped);
            if (_commsHistory.Count > 30) _commsHistory.RemoveAt(0);
            OnLanternMessage?.Invoke(text);
        }

        public void TriggerWin()
        {
            if (_endTriggered) return;
            _endTriggered = true;
            GameSession.Outcome = RunOutcome.Win;
            GameSession.LossReason = LoseReason.None;
            CaptureFinalStats();

            ProceduralAudioManager.Instance?.PlayWinFanfare();
            PostLanternMessage("Stabilization Gate fired! White light sweeping the canyon — Umbral Bloom retreating!");
            SetState(GameState.Won);
            _endSequenceTimer = 1.6f;
        }

        public void TriggerLoss(LoseReason reason)
        {
            if (_endTriggered) return;
            _endTriggered = true;
            GameSession.Outcome = RunOutcome.Lose;
            GameSession.LossReason = reason;
            CaptureFinalStats();

            ProceduralAudioManager.Instance?.PlayLoseDrone();
            PostLanternMessage($"CRITICAL FAILURE: {GameSession.GetLossReasonHeadline(reason)}");
            SetState(GameState.Lost);
            _endSequenceTimer = 1.6f;
        }

        private void CaptureFinalStats()
        {
            GameSession.ElapsedTimeSeconds = ElapsedSeconds;
            GameSession.SectorsSaved = _anomaly != null ? (6 - _anomaly.LostSectorCount) : 6;
            if (_quest != null)
                GameSession.HighestStageReached = Mathf.Max(1, (int)_quest.CurrentStage + 1);
        }

        public void RestartLevel()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(levelSceneName);
        }

        public void ReturnToMainMenu()
        {
            Time.timeScale = 1f;
            GameSession.SkipSplashOnNextMenuReturn = true;
            SceneManager.LoadScene(mainMenuSceneName);
        }

        public void LoadEndScreen()
        {
            Time.timeScale = 1f;
            if (Application.CanStreamedLevelBeLoaded(endScreenSceneName))
                SceneManager.LoadScene(endScreenSceneName);
            else
                Debug.LogWarning($"[GameManager] Scene '{endScreenSceneName}' is not in Build Settings. Run Tools > Umbra Reach > 2. Build All Scenes.");
        }

        public void QuitGame()
        {
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public static string FormatTime(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int mins = total / 60;
            int secs = total % 60;
            return $"{mins:00}:{secs:00}";
        }
    }
}
