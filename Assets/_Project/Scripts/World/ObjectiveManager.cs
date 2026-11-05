using UnityEngine;
using UnityEngine.SceneManagement;

namespace SignalLost
{
    /// <summary>
    /// Works out the current objective from game progress and shows it on the HUD.
    /// Refreshes on scene start and whenever a fuse is collected. Scripted moments
    /// (briefing, valve, lockdown) can still set their own text in between.
    /// </summary>
    public class ObjectiveManager : MonoBehaviour
    {
        static ObjectiveManager instance;

        void Awake() => instance = this;

        void OnEnable()
        {
            if (GameManager.Instance != null) GameManager.Instance.FusesChanged += OnFusesChanged;
        }

        void OnDisable()
        {
            if (GameManager.Instance != null) GameManager.Instance.FusesChanged -= OnFusesChanged;
            if (instance == this) instance = null;
        }

        void Start() => Refresh();

        void OnFusesChanged(int count) => Refresh();

        /// <summary>Recalculate the objective now (e.g. after the lockdown ends).</summary>
        public static void RefreshNow()
        {
            if (instance != null) instance.Refresh();
        }

        void Refresh()
        {
            if (HUDController.Instance != null) HUDController.Instance.SetObjective(Current());
        }

        static string Current()
        {
            var gm = GameManager.Instance;
            bool onIsland = SceneManager.GetActiveScene().name == "IslandExterior";
            bool fuse1 = gm.HasFuse(1), fuse2 = gm.HasFuse(2);

            if (!gm.IsCleared("Briefing")) return "Talk to Dr. Reyes in the safe room";
            if (!gm.IsCleared(CodeKeypad.UnlockedId))
                return gm.IsCleared("CodeBunkerVisited")
                    ? "Enter the armory code at the keypad in the safe room"
                    : "Find the armory code in the maintenance bunker northwest of the safe room";
            if (!gm.HasArcPistol) return "Take the Arc Pistol from the armory";
            if (!fuse1 || !fuse2)
            {
                if (onIsland)
                    return gm.IsCleared(PowerSwitch.PoweredId)
                        ? "Ride the freight elevator down"
                        : "Restore power at the generator bunker east of the road";
                if (!fuse1 && !fuse2) return "Recover Override Fuses 1 (Wing A) and 2 (Wing B)";
                return fuse1 ? "Recover Override Fuse 2 in Wing B" : "Recover Override Fuse 1 in Wing A";
            }
            if (!onIsland)
                return gm.IsCleared(WiringPuzzle.SolvedId)
                    ? "Return to the freight elevator"
                    : "Rewire the elevator junction box in the hub";
            if (gm.IsCleared(BossController.DefeatedId))
            {
                if (RescueReyes.Required && !RescueReyes.Carrying) return "Go back to the safe room and pick up Dr. Reyes";
                return RescueReyes.Carrying ? "Carry Dr. Reyes to the extraction boat" : "Board the extraction boat";
            }
            if (gm.IsCleared(WaveSpawner.CompletedId)) return "Take the service road to the pier and destroy Unit 00-Titan";
            if (!gm.HasFuse(3)) return "Climb to the radio tower and take Override Fuse 3";
            return "Insert the fuses at the radio tower console";
        }
    }
}
