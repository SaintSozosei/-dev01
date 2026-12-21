using UnityEngine;
using UnityEngine.InputSystem;

namespace UmbraReach.Plague
{
    /// <summary>
    /// Mouse-first input (GDD §5.7). Left-click raycasts the board: the nearest IClickable (bubble, Purge Shuttle,
    /// Relay Console) is activated; otherwise the sector under the cursor is selected (or picked as Patient Zero).
    /// The Command Reticle uses the same entry point (ActivateAt). Clicks over HUD panels are ignored.
    /// Also handles global keys: 1/2/3 speed, P pause toggle, Tab Evolution Tree, Esc pause menu,
    /// and editor/development debug keys F1 (+10 BP), F3 (advance stage), F4 (force eclipse).
    /// </summary>
    public class ClickTargetRouter : MonoBehaviour
    {
        public static ClickTargetRouter Instance { get; private set; }

        [SerializeField] private Camera cam;

        private readonly RaycastHit[] _hits = new RaycastHit[32];

        private void Awake()
        {
            Instance = this;
            if (cam == null) cam = Camera.main;
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Update()
        {
            var om = OutbreakManager.Instance;
            if (om == null || om.HasEnded) return;

            HandleKeys(om);

            var mouse = Mouse.current;
            if (mouse == null || cam == null || om.IsPausedByMenu) return;
            if (!mouse.leftButton.wasPressedThisFrame) return;
            Vector2 mp = mouse.position.ReadValue();
            if (PlagueUIBlocker.IsPointerOverUI(mp)) return;
            if (EvolutionTreeUI.IsOpen || TutorialController.IsOpen || RPGDialogueUI.IsOpen) return;

            Ray ray = cam.ScreenPointToRay(mp);
            int n = Physics.RaycastNonAlloc(ray, _hits, 1000f, ~0, QueryTriggerInteraction.Collide);
            IClickable best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var c = _hits[i].collider.GetComponentInParent<IClickable>();
                if (c == null || !c.IsClickable) continue;
                if (_hits[i].distance < bestDist) { bestDist = _hits[i].distance; best = c; }
            }

            SectorNode sector = om.SectorAtRay(ray);

            ActivateAt(null, best, sector);
        }

        /// <summary>Shared action for mouse and reticle: clickable first, else sector selection.</summary>
        public void ActivateAt(CommandReticleController source, IClickable clickable, SectorNode sector)
        {
            var om = OutbreakManager.Instance;
            if (om == null || om.HasEnded || om.IsPausedByMenu) return;

            // Before Patient Zero, only sector picks are meaningful.
            if (om.PatientZero == null)
            {
                if (sector != null) om.TryPickPatientZero(sector);
                return;
            }

            if (clickable != null && clickable.IsClickable)
            {
                clickable.OnPrimaryAction();
                return;
            }
            if (sector != null) om.SelectSector(sector);
        }

        private void HandleKeys(OutbreakManager om)
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (TutorialController.IsOpen)
            {
                if (kb.escapeKey.wasPressedThisFrame) TutorialController.Instance?.Close(true);   // Esc = Skip
                return;   // the tutorial owns the keyboard while it is open
            }

            if (RPGDialogueUI.IsOpen) return; // RPG terminal owns Space/Enter while open

            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (EvolutionTreeUI.IsOpen) EvolutionTreeUI.Instance?.SetOpen(false);
                else if (RPGDialogueUI.IsLogOpen) RPGDialogueUI.Instance?.SetLogOpen(false);
                else PlagueHUDController.Instance?.TogglePauseMenu();
                return;
            }
            if (kb.tabKey.wasPressedThisFrame && om.PatientZero != null && !om.IsPausedBy("menu"))
            {
                EvolutionTreeUI.Instance?.Toggle();
                return;
            }
            if (om.IsPausedByMenu || EvolutionTreeUI.IsOpen) return;

            if (kb.lKey.wasPressedThisFrame) RPGDialogueUI.Instance?.ToggleLog();
            if (kb.rKey.wasPressedThisFrame) om.TryTriggerSporeSurge();
            if (kb.digit1Key.wasPressedThisFrame) om.SetSpeed(1);
            if (kb.digit2Key.wasPressedThisFrame) om.SetSpeed(2);
            if (kb.digit3Key.wasPressedThisFrame) om.SetSpeed(3);
            if (kb.pKey.wasPressedThisFrame) om.SetSpeed(om.Speed == 0 ? 1 : 0);

            if (Application.isEditor || Debug.isDebugBuild)
            {
                if (kb.f1Key.wasPressedThisFrame) om.DebugAddBioPoints(10);
                if (kb.f3Key.wasPressedThisFrame)
                {
                    var pq = PhaseQuestManager.Instance;
                    if (pq != null && pq.Current == Phase.BreachQuarantine && pq.Gate != null && !pq.Gate.IsOpen) pq.Gate.BeginDrop();
                    else if (pq != null && om.PatientZero != null) pq.Advance(pq.Current);
                }
                if (kb.f4Key.wasPressedThisFrame && om.Cycle != null) om.Cycle.ForceEclipseNow();
            }
        }
    }
}
