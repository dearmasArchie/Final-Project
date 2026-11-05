using UnityEngine;

namespace SignalLost
{
    /// <summary>Walking, sprinting with stamina, jumping, gravity, and mouse look.</summary>
    [RequireComponent(typeof(CharacterController), typeof(PlayerInputReader))]
    public class FirstPersonController : MonoBehaviour
    {
        public const string SensitivityKey = "MouseSensitivity";

        [SerializeField] Transform cameraPivot;

        [Header("Movement")]
        [SerializeField] float walkSpeed = 4.5f;
        [SerializeField] float sprintSpeed = 7f;
        [SerializeField] float jumpHeight = 1.1f;
        [SerializeField] float gravity = -20f;

        [Header("Stamina")]
        [SerializeField] float maxStamina = 100f;
        [SerializeField] float sprintDrainPerSecond = 25f;
        [SerializeField] float regenPerSecond = 18f;
        [SerializeField] float regenDelay = 1f;

        [Header("Crouch (hold Left Ctrl)")]
        [SerializeField, Tooltip("Capsule height while crouched")] float crouchHeight = 1.1f;
        [SerializeField, Range(0.2f, 1f), Tooltip("Walking speed while crouched, as a fraction of normal")] float crouchSpeedFactor = 0.5f;
        [SerializeField, Tooltip("How fast the player lowers and rises")] float crouchTransitionSpeed = 9f;

        [Header("Look")]
        [Tooltip("Degrees per mouse pixel at sensitivity 1. The Settings menu scales this.")]
        [SerializeField] float baseLookSpeed = 0.1f;

        CharacterController controller;
        PlayerInputReader input;
        float pitch;
        float verticalVelocity;
        float stamina;
        float regenTimer;

        float standingHeight;
        Vector3 standingCenter;
        float crouchBlend;                 // 0 standing, 1 fully crouched
        CameraShake cameraShake;
        Vector3 cameraRestPosition;

        public bool IsCrouching { get; private set; }

        public float Stamina01 => stamina / maxStamina;
        public bool IsSprinting { get; private set; }

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            input = GetComponent<PlayerInputReader>();
            stamina = maxStamina;
            standingHeight = controller.height;
            standingCenter = controller.center;
            if (cameraPivot != null)
            {
                cameraShake = cameraPivot.GetComponent<CameraShake>();
                cameraRestPosition = cameraPivot.localPosition;
            }
            if (!TryGetComponent<FootstepPlayer>(out _)) gameObject.AddComponent<FootstepPlayer>();
            if (!TryGetComponent<FallRecovery>(out _)) gameObject.AddComponent<FallRecovery>();
        }

        void OnEnable() => SetCursorLocked(true);

        void Update()
        {
            // Esc is handled by MenuController (pause menu).
            if (Time.timeScale == 0f) return;

            if (Cursor.lockState == CursorLockMode.Locked) UpdateLook();
            UpdateCrouch();
            UpdateMovement();
            UpdateStamina();

            if (HUDController.Instance != null) HUDController.Instance.SetStamina(Stamina01);
        }

        void UpdateLook()
        {
            float sensitivity = PlayerPrefs.GetFloat(SensitivityKey, 1f);
            Vector2 look = input.Look.ReadValue<Vector2>() * baseLookSpeed * sensitivity;
            transform.Rotate(0f, look.x, 0f);
            pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);
            cameraPivot.localEulerAngles = new Vector3(pitch, 0f, 0f);
        }

        void UpdateMovement()
        {
            Vector2 move2 = Vector2.ClampMagnitude(input.Move.ReadValue<Vector2>(), 1f);
            bool wantsSprint = input.Sprint.IsPressed() && move2.y > 0.1f && !RescueReyes.Carrying && !IsCrouching;
            IsSprinting = wantsSprint && stamina > 0f;

            float speed = IsSprinting ? sprintSpeed : walkSpeed;
            if (RescueReyes.Carrying) speed *= RescueReyes.CarrySpeedFactor;
            if (IsCrouching) speed *= crouchSpeedFactor;
            Vector3 move = transform.TransformDirection(new Vector3(move2.x, 0f, move2.y)) * speed;

            if (controller.isGrounded)
            {
                verticalVelocity = -2f; // keeps the controller pressed onto slopes
                if (input.Jump.WasPressedThisFrame()) verticalVelocity = Mathf.Sqrt(2f * jumpHeight * -gravity);
            }
            verticalVelocity += gravity * Time.deltaTime;
            move.y = verticalVelocity;
            controller.Move(move * Time.deltaTime);
        }

        /// <summary>Hold Left Ctrl to crouch; the player only stands back up when there is room overhead.</summary>
        void UpdateCrouch()
        {
            if (input.Crouch.IsPressed()) IsCrouching = true;
            else if (IsCrouching && CanStandUp()) IsCrouching = false;

            crouchBlend = Mathf.MoveTowards(crouchBlend, IsCrouching ? 1f : 0f, crouchTransitionSpeed * Time.deltaTime);
            ApplyCrouch();
        }

        void ApplyCrouch()
        {
            float height = Mathf.Lerp(standingHeight, crouchHeight, Mathf.SmoothStep(0f, 1f, crouchBlend));
            float drop = standingHeight - height;
            controller.height = height;
            controller.center = standingCenter + Vector3.down * (drop / 2f);   // the feet stay where they are, the top comes down

            Vector3 offset = Vector3.down * drop;                               // the eyes come down with the top of the capsule
            if (cameraShake != null) cameraShake.BaseOffset = offset;
            else if (cameraPivot != null) cameraPivot.localPosition = cameraRestPosition + offset;
        }

        bool CanStandUp()
        {
            float radius = controller.radius;
            Vector3 feet = transform.position + transform.TransformVector(standingCenter) - Vector3.up * (standingHeight / 2f);
            Vector3 bottom = feet + Vector3.up * (crouchHeight - radius);
            Vector3 top = feet + Vector3.up * (standingHeight - radius);
            return !Physics.CheckCapsule(bottom, top, radius * 0.9f, ~(1 << gameObject.layer), QueryTriggerInteraction.Ignore);
        }

        /// <summary>Stand up at once (the ending puts the player on the boat).</summary>
        public void ResetCrouch()
        {
            IsCrouching = false;
            crouchBlend = 0f;
            if (controller != null) ApplyCrouch();
        }

        void UpdateStamina()
        {
            if (IsSprinting)
            {
                stamina = Mathf.Max(0f, stamina - sprintDrainPerSecond * Time.deltaTime);
                regenTimer = regenDelay;
            }
            else if (regenTimer > 0f)
            {
                regenTimer -= Time.deltaTime;
            }
            else
            {
                stamina = Mathf.Min(maxStamina, stamina + regenPerSecond * Time.deltaTime);
            }
        }

        /// <summary>Menus call this with false to free the mouse, and true when returning to the game.</summary>
        public static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
