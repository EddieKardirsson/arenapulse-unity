using ArenaPulse.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ArenaPulse.Player
{
    /// <summary>
    /// Top-down player movement (WASD / arrow keys / gamepad left stick) with smooth rotation toward the
    /// movement direction. Binds the arena camera to itself on start.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerController : MonoBehaviour
    {
        [SerializeField] private float moveSpeed = 6.5f;
        [SerializeField] private float rotationSpeed = 1520f;

        private Rigidbody2D rb;
        private Vector2 moveInput;

        public float MoveSpeedMultiplier { get; set; } = 1f;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
        }

        private void Start()
        {
            Camera mainCamera = Camera.main;
            if (mainCamera != null && mainCamera.TryGetComponent(out CameraFollow2D cameraFollow))
            {
                cameraFollow.SetTarget(transform);
            }
        }

        private void Update()
        {
            moveInput = ReadMoveInput();

            // Kenney top-down character sprites face +X, so the movement angle maps directly to rotation.
            if (moveInput.sqrMagnitude > 0.0001f)
            {
                float targetAngle = Mathf.Atan2(moveInput.y, moveInput.x) * Mathf.Rad2Deg;
                float angle = Mathf.MoveTowardsAngle(rb.rotation, targetAngle, rotationSpeed * Time.deltaTime);
                rb.MoveRotation(angle);
            }
        }

        private void FixedUpdate()
        {
            rb.linearVelocity = moveInput * (moveSpeed * MoveSpeedMultiplier);
        }

        private static Vector2 ReadMoveInput()
        {
            Vector2 input = Vector2.zero;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) input.y += 1f;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) input.y -= 1f;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) input.x += 1f;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) input.x -= 1f;
            }

            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                input += gamepad.leftStick.ReadValue();
            }

            // Diagonals (and keyboard + stick together) must not be faster than cardinal movement.
            if (input.sqrMagnitude > 1f)
            {
                input.Normalize();
            }

            return input;
        }
    }
}
