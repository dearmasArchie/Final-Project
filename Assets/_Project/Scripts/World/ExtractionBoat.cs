using UnityEngine;

namespace SignalLost
{
    /// <summary>The rescue boat at the pier. Boarding it after the Titan is destroyed (and Dr. Reyes is on board) wins the game.</summary>
    public class ExtractionBoat : MonoBehaviour, IInteractable
    {
        bool TitanDown => GameManager.Instance.IsCleared(BossController.DefeatedId);
        bool NeedsReyes => RescueReyes.Required && !RescueReyes.Carrying;
        bool Ready => TitanDown && !NeedsReyes && !EndingSequence.Running;

        public string Prompt =>
            !TitanDown ? "The Titan is blocking the dock" :
            NeedsReyes ? "Dr. Reyes is still in the safe room" :
            RescueReyes.Carrying ? "Board Extraction Boat with Dr. Reyes" : "Board Extraction Boat";

        public bool CanInteract => Ready;

        public void Interact(GameObject interactor) => EndingSequence.Begin(transform);
    }
}
