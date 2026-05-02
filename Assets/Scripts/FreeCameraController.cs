using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public class FreeCameraController : MonoBehaviour
{
    [SerializeField]
    [Min(0f)]
    private float moveSpeed = 5f;

    [SerializeField]
    [Min(0f)]
    private float acceleratedSpeed = 15f;

    [SerializeField]
    [Min(0f)]
    private float lookSensitivity = 0.12f;

    [SerializeField]
    private float minPitch = -89f;

    [SerializeField]
    private float maxPitch = 89f;

    private float yaw;
    private float pitch;
    private bool isLooking;

    private void Awake()
    {
        SyncRotation();
    }

    private void OnDisable()
    {
        ReleaseCursor();
    }

    private void Update()
    {
        HandleMouseLook();
        HandleMovement();
    }

    private void HandleMovement()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        Vector3 movement = Vector3.zero;

        if (keyboard.wKey.isPressed)
            movement += transform.forward;
        if (keyboard.sKey.isPressed)
            movement -= transform.forward;
        if (keyboard.dKey.isPressed)
            movement += transform.right;
        if (keyboard.aKey.isPressed)
            movement -= transform.right;

        if (movement.sqrMagnitude <= Mathf.Epsilon)
            return;

        float speed = IsAccelerating(keyboard) ? acceleratedSpeed : moveSpeed;
        transform.position += movement.normalized * speed * Time.deltaTime;
    }

    private void HandleMouseLook()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null)
            return;

        if (mouse.rightButton.wasPressedThisFrame)
        {
            SyncRotation();
            isLooking = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        if (mouse.rightButton.wasReleasedThisFrame)
        {
            isLooking = false;
            ReleaseCursor();
        }

        if (!isLooking)
            return;

        Vector2 lookDelta = mouse.delta.ReadValue();
        yaw += lookDelta.x * lookSensitivity;
        pitch -= lookDelta.y * lookSensitivity;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);

        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
    }

    private static bool IsAccelerating(Keyboard keyboard)
    {
        return keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
    }

    private void SyncRotation()
    {
        Vector3 angles = transform.eulerAngles;
        yaw = angles.y;
        pitch = NormalizeAngle(angles.x);
    }

    private static float NormalizeAngle(float angle)
    {
        return angle > 180f ? angle - 360f : angle;
    }

    private static void ReleaseCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}
