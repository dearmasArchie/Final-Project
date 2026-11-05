using UnityEngine;

namespace SignalLost
{
    /// <summary>
    /// After the Titan falls, Dr. Reyes (who can't walk) has to be carried from the safe room to the boat. Added next to his
    /// DialogueSource: once the Titan is defeated this takes over the E prompt, picks him up (the seated model disappears), and
    /// while carrying the player walks slower and can't shoot. EndingSequence seats him on the boat. Not carrying is the default,
    /// so a scene without Dr. Reyes behaves like before (the boat needs no rescue).
    /// </summary>
    public class RescueReyes : MonoBehaviour, IInteractable
    {
        public const float CarrySpeedFactor = 0.6f;

        // Where Dr. Reyes appears in the player's camera while carried
        static readonly Vector3 CarryPosition = new Vector3(0.15f, -1.0f, 0.9f);
        static readonly Vector3 CarryRotation = new Vector3(-20f, 180f, 15f);

        // The model inside ReyesVisual is nudged and turned while carried (tuned by hand in the Inspector), then put back for the boat
        static readonly Vector3 CarryModelPosition = new Vector3(0.44f, 0.06f, 0.11f);
        static readonly Vector3 CarryModelRotation = new Vector3(-3.132f, 26.045f, 17.664f);

        static RescueReyes instance;

        public static bool Carrying { get; private set; }

        /// <summary>True when this scene has a Dr. Reyes to rescue before boarding.</summary>
        public static bool Required => instance != null;

        DialogueSource dialogue;
        Collider body;
        Transform visual;
        Transform model;
        Vector3 modelRestPosition;
        Quaternion modelRestRotation;

        bool BossDown => GameManager.Instance != null && GameManager.Instance.IsCleared(BossController.DefeatedId);

        public string Prompt => "Pick up Dr. Reyes";
        public bool CanInteract => BossDown && !Carrying;

        void Awake()
        {
            instance = this;
            Carrying = false;
            dialogue = GetComponent<DialogueSource>();
            body = GetComponent<Collider>();
            visual = transform.Find("ReyesVisual");
            model = visual != null && visual.childCount > 0 ? visual.GetChild(0) : null;
            if (model != null)
            {
                modelRestPosition = model.localPosition;
                modelRestRotation = model.localRotation;
            }
        }

        void OnDestroy()
        {
            if (instance != this) return;
            instance = null;
            Carrying = false;
        }

        void Update()
        {
            // The briefing dialogue gives way to the rescue prompt once the Titan is down (PlayerInteraction skips disabled ones)
            if (dialogue != null && dialogue.enabled == BossDown) dialogue.enabled = !BossDown;
        }

        public void Interact(GameObject interactor)
        {
            Carrying = true;
            if (body != null) body.enabled = false;
            var cam = Camera.main;
            if (visual != null && cam != null)
            {
                // Held upright in front of the player, facing them and leaning a little on their shoulder
                visual.SetParent(cam.transform, false);
                visual.localPosition = CarryPosition;
                visual.localRotation = Quaternion.Euler(CarryRotation);
                visual.localScale = Vector3.one;
                if (model != null)
                {
                    model.localPosition = CarryModelPosition;
                    model.localRotation = Quaternion.Euler(CarryModelRotation);
                }
            }
            else if (visual != null) visual.gameObject.SetActive(false);
            if (HUDController.Instance != null)
            {
                HUDController.Instance.SetEventText("Carrying Dr. Reyes – you move slower and can't shoot");
                HUDController.Instance.ShowRadio("DR. REYES", "Thank you... get me to the boat. Don't stop, the Purge is still counting down!", 6f);
            }
            ObjectiveManager.RefreshNow();
        }

        /// <summary>Puts Dr. Reyes on the boat deck for the ending, sitting at the given spot.</summary>
        public static void SeatOnBoat(Transform boat, Vector3 spot, Vector3 facing)
        {
            if (instance == null || !Carrying || instance.visual == null) return;
            var visual = instance.visual;
            visual.SetParent(boat, true);
            if (instance.model != null)
            {
                instance.model.localPosition = instance.modelRestPosition;
                instance.model.localRotation = instance.modelRestRotation;
            }
            visual.position = spot;
            if (facing.sqrMagnitude > 0.01f) visual.rotation = Quaternion.LookRotation(facing, Vector3.up);
            visual.gameObject.SetActive(true);
            if (HUDController.Instance != null) HUDController.Instance.SetEventText(null);
        }
    }
}
