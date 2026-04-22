using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CameraController : MonoBehaviour
{
    public float moveSpeed = 12f;
    public float fastMoveMultiplier = 2.5f;
    public float mouseSensitivity = 3f;
    public bool holdRightMouseToLook = true;
    public bool lockCursorWhileLooking = true;
    public bool useUnscaledTime = false;

    private float yaw;
    private float pitch;
    private Transform cameraTransform;

    void Start() {
        Camera attachedCamera = GetComponent<Camera>();
        Camera mainCamera = Camera.main;
        if (attachedCamera != null) {
            cameraTransform = transform;
        }
        else if (mainCamera != null) {
            cameraTransform = mainCamera.transform;
        }
        else {
            enabled = false;
            return;
        }

        Vector3 euler = cameraTransform.rotation.eulerAngles;
        yaw = euler.y;
        pitch = euler.x;
        if (pitch > 180f) {
            pitch -= 360f;
        }
    }

    void Update() {
        if (cameraTransform == null) {
            Camera mainCamera = Camera.main;
            if (mainCamera == null) {
                return;
            }
            cameraTransform = mainCamera.transform;
        }

        float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        bool looking = !holdRightMouseToLook || Input.GetMouseButton(1);

        if (looking) {
            yaw += Input.GetAxis("Mouse X") * mouseSensitivity;
            pitch -= Input.GetAxis("Mouse Y") * mouseSensitivity;
            pitch = Mathf.Clamp(pitch, -89f, 89f);
            cameraTransform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        if (lockCursorWhileLooking) {
            Cursor.lockState = looking ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !looking;
        }

        Vector3 moveDelta = Vector3.zero;
        moveDelta += cameraTransform.forward * Input.GetAxisRaw("Vertical");
        moveDelta += cameraTransform.right * Input.GetAxisRaw("Horizontal");

        if (Input.GetKey(KeyCode.Space)) {
            moveDelta += Vector3.up;
        }

        float currentSpeed = moveSpeed;
        if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ||
            Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) {
            currentSpeed *= fastMoveMultiplier;
        }

        if (moveDelta.sqrMagnitude > 1f) {
            moveDelta.Normalize();
        }

        cameraTransform.position += moveDelta * currentSpeed * dt;
    }
}
